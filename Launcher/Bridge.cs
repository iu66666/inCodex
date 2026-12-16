using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Reflection;

class Pipe {
    readonly AnonymousPipeServerStream send = new AnonymousPipeServerStream(PipeDirection.Out,HandleInheritability.Inheritable);
    readonly AnonymousPipeServerStream receive = new AnonymousPipeServerStream(PipeDirection.In,HandleInheritability.Inheritable);
    public readonly JavaScriptSerializer json = new JavaScriptSerializer();
    public Process process;
    int number;
    readonly byte[] buffer = new byte[16384];
    int pos, end;
    [StructLayout(LayoutKind.Sequential)]
    struct Startup {
        public int size;
        public IntPtr reserved, desktop, title;
        public int x,y,w,h,cx,cy,fill,flags;
        public short show, count;
        public IntPtr data,input,output,error;
    }
    struct Child { public IntPtr process,thread; public int pid,tid; }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateProcess(string exe,StringBuilder args,IntPtr pa,IntPtr ta,bool inherit,uint flags,IntPtr env,string cwd,ref Startup info,out Child child);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    public Pipe(string path, string extra) {
        string args="--remote-debugging-pipe --remote-debugging-io-pipes="+send.GetClientHandleAsString()+","+receive.GetClientHandleAsString()+" "+extra;
        var info=new Startup{size=Marshal.SizeOf(typeof(Startup))};
        Child child;
        if(!CreateProcess(path,new StringBuilder("\""+path+"\" "+args),IntPtr.Zero,IntPtr.Zero,true,0,IntPtr.Zero,Path.GetDirectoryName(path),ref info,out child))
            throw new System.ComponentModel.Win32Exception();
        try { process=Process.GetProcessById(child.pid); }
        finally { CloseHandle(child.thread); CloseHandle(child.process); }
        send.DisposeLocalCopyOfClientHandle();
        receive.DisposeLocalCopyOfClientHandle();
    }

    // Chromium JSON pipe frames are separated by a zero byte.
    string Frame() {
        using(var bytes=new MemoryStream()) {
            while(true) {
                if(pos==end) {
                    pos=0;
                    end=receive.Read(buffer,0,buffer.Length);
                    if(end==0)throw new EndOfStreamException();
                }
                int stop=Array.IndexOf(buffer,(byte)0,pos,end-pos);
                int count=(stop<0?end:stop)-pos;
                bytes.Write(buffer,pos,count);
                pos+=count;
                if(stop>=0){pos++;return Encoding.UTF8.GetString(bytes.GetBuffer(),0,(int)bytes.Length);}
            }
        }
    }
    public dynamic Call(string method,object args=null,string session=null) {
        int id=++number;
        var msg=new Dictionary<string,object>{{"id",id},{"method",method},{"params",args??new {}}};
        if(session!=null)msg.Add("sessionId",session);
        var data=Encoding.UTF8.GetBytes(json.Serialize(msg)+"\0");
        send.Write(data,0,data.Length);
        for(;;) {
            var response=json.Deserialize<Dictionary<string,object>>(Frame());
            if(!response.ContainsKey("id") || (int)response["id"]!=id)continue;
            if(response.ContainsKey("error"))throw new InvalidOperationException(method);
            return response["result"];
        }
    }
}

class Page {
    public readonly Usage usage=new Usage();
    Pipe pipe;
    string session;
    int context;
    public Page(Pipe p,string target) {
        pipe=p;
        session=(string)p.Call("Target.attachToTarget",new {targetId=target,flatten=true})["sessionId"];
        string frame=p.Call("Page.getFrameTree",null,session)["frameTree"]["frame"]["id"];
        context=p.Call("Page.createIsolatedWorld",new {frameId=frame,worldName="CodexMeter"},session)["executionContextId"];
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("bar.js"))) Eval(reader.ReadToEnd());
    }
    public dynamic Eval(string script) {
        var reply=pipe.Call("Runtime.evaluate",new {expression=script,contextId=context,returnByValue=true},session);
        if(reply.ContainsKey("exceptionDetails"))throw new InvalidOperationException("Page script");
        var result=reply["result"];
        return result.ContainsKey("value") ? result["value"] : null;
    }
    public void Detach(){pipe.Call("Target.detachFromTarget",new {sessionId=session});}
}

class Usage {
    readonly Dictionary<string,Log> logs=new Dictionary<string,Log>();
    readonly Dictionary<string,DateTime> missing=new Dictionary<string,DateTime>();
    readonly string home=Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"),"sessions");
    public Dictionary<string,object[]> Read(IEnumerable<string[]> visible) {
        var rows=new Dictionary<string,object[]>();
        var groups=visible.GroupBy(k=>k[0]).ToArray();
        foreach(var old in logs.Keys.Except(groups.Select(g=>g.Key)).ToList())logs.Remove(old);
        foreach(var group in groups) {
            Guid id;
            if(!Guid.TryParseExact(group.Key,"D",out id))continue;
            DateTime until;
            if(missing.TryGetValue(group.Key,out until) && until>DateTime.UtcNow)continue;
            Log log;
            if(!logs.TryGetValue(group.Key,out log)) {
                var path=Directory.EnumerateFiles(home,"rollout-*-"+id+".jsonl",SearchOption.AllDirectories).FirstOrDefault();
                if(path==null){missing[group.Key]=DateTime.UtcNow.AddSeconds(30);continue;}
                missing.Remove(group.Key);
                logs[group.Key]=log=new Log{path=path};
            }
            try { log.Read(); }
            catch(IOException){logs.Remove(group.Key);continue;}
            var keys=new HashSet<string>(group.SelectMany(g=>g.Skip(1)));
            foreach(var t in log.rows) {
                if(t.state!="已完成" || t.calls==0 || !keys.Contains(t.id))continue;
                rows[group.Key+"/"+t.id]=new object[]{t.model,t.effort,t.ms,t.input,t.cached,t.output,t.Details};
            }
        }
        return rows;
    }
}
