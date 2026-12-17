using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;

class Launcher {
    internal const string Family="OpenAI.Codex_2p2nqsd0c76g0";
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
    static extern int GetPackagesByPackageFamily(string family, ref uint count, IntPtr[] names, ref uint length, IntPtr buffer);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
    static extern int GetPackagePathByFullName(string name, ref uint length, StringBuilder path);
    public static string Locate() {
        uint count=0,length=0;
        GetPackagesByPackageFamily(Family,ref count,null,ref length,IntPtr.Zero);
        if(count==0)return null;
        var names=new IntPtr[count];
        var buffer=Marshal.AllocHGlobal((int)length*2);
        try {
            if(GetPackagesByPackageFamily(Family,ref count,names,ref length,buffer)!=0)return null;
            foreach(var ptr in names) {
                var name=Marshal.PtrToStringUni(ptr);
                uint size=1024;
                var path=new StringBuilder((int)size);
                if(GetPackagePathByFullName(name,ref size,path)!=0)continue;
                string exe=Path.Combine(path.ToString(),"app","ChatGPT.exe");
                if(File.Exists(exe))return exe;
            }
        } finally {Marshal.FreeHGlobal(buffer);}
        return null;
    }

    static volatile bool paused;
    static volatile string status="等待 Codex 页面";
    static void MonitorApp(Pipe pipe) {
        var pages=new Dictionary<string,Page>();
        var watch=Stopwatch.StartNew();
        while(!pipe.process.HasExited) {
            var seen=new HashSet<string>();
            int shown=0;
            foreach(var t in pipe.Call("Target.getTargets")["targetInfos"]) {
                string url=t["url"],id=t["targetId"];
                if((string)t["type"]!="page" || !url.StartsWith("app://-/",StringComparison.Ordinal))continue;
                seen.Add(id);
                try {
                    Page page;
                    if(!pages.TryGetValue(id,out page))pages[id]=page=new Page(pipe,id);
                    var keys=pipe.json.Deserialize<string[][]>(pipe.json.Serialize(page.Eval("meterQuery()")));
                    var rows=paused ? new Dictionary<string,object[]>() : page.usage.Read(keys);
                    page.Eval("meterPaint("+pipe.json.Serialize(rows)+")");
                    shown+=rows.Count;
                } catch(InvalidOperationException) {
                    // A reload invalidates its isolated world. Reattach on the next tick.
                    Page old;
                    if(pages.TryGetValue(id,out old)){
                        pages.Remove(id);
                        try{old.Detach();}catch(InvalidOperationException){}
                    }
                }
            }
            foreach(var key in pages.Keys.Except(seen).ToArray())pages.Remove(key);
            status=paused?"已暂停":shown>0?"已匹配 "+shown+" 轮":pages.Count>0?"等待可匹配的完整回复":"等待 Codex 页面";
            if(pages.Count==0 && watch.Elapsed.TotalSeconds>25) status="未匹配客户端页面";
            Thread.Sleep(1300);
        }
    }

    static void Run(Pipe p) {
        var start=Stopwatch.StartNew();
        var worker=new Thread(()=>{
            try { MonitorApp(p); }
            catch(Exception){status="增强未连接，保留原生界面";}
        }){IsBackground=true};
        worker.Start();
        using(var icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath))
        using(var tray=new NotifyIcon{Icon=icon,Visible=true})
        using(var menu=new ContextMenuStrip())
        using(var clock=new System.Windows.Forms.Timer{Interval=1200}) {
            IntPtr linkedWindow=IntPtr.Zero;
            var label=menu.Items.Add(status);
            label.Enabled=false;
            var toggle=menu.Items.Add("暂停显示");
            toggle.Click+=(s,e)=>{paused=!paused;toggle.Text=paused?"恢复显示":"暂停显示";};
            tray.ContextMenuStrip=menu;
            bool warned=false;
            clock.Tick+=(s,e)=>{
                if(p.process.HasExited) {
                    if(start.Elapsed.TotalSeconds<5 && !Running())Info("启动进程提前退出，请从原入口打开 Codex。");
                    Application.ExitThread(); return;
                }
                // A direct launch may lack the package identity used for the taskbar icon.
                p.process.Refresh();
                var window=p.process.MainWindowHandle;
                if(window!=IntPtr.Zero && window!=linkedWindow && TaskbarIdentity.Apply(window,p.process.Id))
                    linkedWindow=window;
                label.Text=start.Elapsed.TotalSeconds>25 && status=="等待 Codex 页面" ? "客户端未响应管道" : status;
                tray.Text="inCodex · "+label.Text;
                if(!warned && start.Elapsed.TotalSeconds>25 && (label.Text.Contains("未") || label.Text.Contains("保留"))) {
                    warned=true;
                    tray.ShowBalloonTip(5000,"inCodex",label.Text+"。可继续使用原生界面。",ToolTipIcon.Info);
                }
            };
            clock.Start(); Application.Run(); tray.Visible=false;
        }
    }
    public static bool Running(){
        return Process.GetProcessesByName("ChatGPT").Any(p=>{
            try{return p.MainModule.FileName.IndexOf(@"\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0;}
            catch(Exception){return p.MainWindowHandle!=IntPtr.Zero;}
        });
    }
    static void Info(string text){MessageBox.Show(text,"inCodex",MessageBoxButtons.OK,MessageBoxIcon.Information);}
    [STAThread] static void Main(){
        Application.EnableVisualStyles();
        bool first;
        // Share the single-instance lock with releases before the rename.
        using(var mutex=new Mutex(true,@"Local\CodexMeterLauncher_v1",out first)){
            if(!first){Info("增强启动器已运行，请查看系统托盘。");return;}
            try{
                if(Running()){Info("Codex 正在运行。请先保存工作并从托盘完全退出 Codex，再打开此启动器。当前会话未更改。");return;}
                var exe=Locate();
                if(exe==null){Info("找不到受支持的 Windows 版 Codex，请使用原入口。");return;}
                Run(new Pipe(exe,""));
            }catch(Exception ex){Info("启动器无法连接，请使用原入口。\n"+ex.Message);}
            GC.KeepAlive(mutex);
        }
    }
}
