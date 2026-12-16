using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Runtime.InteropServices;

class Turn {
    public string id, model="—", effort="", time, state="进行中";
    public long input, cached, output, ms;
    public int calls;
    public string Cache { get { return input==0 ? "—" : (100.0*cached/input).ToString("0.0")+"%"; } }
    public string Duration { get { return ms>0 ? (ms/1000.0).ToString("0.#")+"s" : state; } }
    public string Speed { get { return ms>0 ? (output*1000.0/ms).ToString("0.#")+" tok/s" : "—"; } }
    public string Details { get { return String.Format("{0}  ·  {1} {2}  ·  {3} 次请求\n输入 {4:N0}    缓存 {5:N0}    未命中 {6:N0}\n输出 {7:N0}    总计 {8:N0}    全程均速 {9}    耗时 {10}",time,model,effort,calls,input,cached,input-cached,output,input+output,Speed,Duration); } }
}

class Log {
    public readonly List<Turn> rows=new List<Turn>();
    public string path;
    long offset, total=-1;
    Turn active;
    public static string Field(string s,string key) {
        return Regex.Match(s,"\""+key+"\":\"([^\"]*)\"").Groups[1].Value;
    }
    static long Num(string s,string key) {
        long n;
        long.TryParse(Regex.Match(s,"\""+key+"\":([0-9]+)").Groups[1].Value,out n);
        return n;
    }
    void Parse(string s) {
        if(s.Contains("\"type\":\"turn_context\"") && active!=null) {
            active.model=Field(s,"model");
            active.effort=Field(s,"effort");
            return;
        }
        int i=s.IndexOf("\"payload\":{\"type\":\"",StringComparison.Ordinal);
        if(i<0 || i>200 || !s.Substring(0,i).Contains("\"event_msg\"")) return;
        string kind=Field(s.Substring(i,Math.Min(90,s.Length-i)),"type");
        if(kind=="task_started") {
            if(active!=null) active.state="未完成";
            active=new Turn {id=Field(s,"turn_id"),time=DateTimeOffset.Parse(Field(s,"timestamp")).LocalDateTime.ToString("MM/dd HH:mm")};
            rows.Add(active);
        } else if(kind=="token_count" && s.Contains("\"total_token_usage\":{")) {
            // Repeated snapshots can contain the same last request.
            long next=Num(s,"total_tokens");
            if(next==total) return;
            total=next;
            int pos=s.IndexOf("\"last_token_usage\":{",StringComparison.Ordinal);
            if(active==null || pos<0) return;
            string usage=s.Substring(pos);
            active.input+=Num(usage,"input_tokens");
            active.cached+=Num(usage,"cached_input_tokens");
            active.output+=Num(usage,"output_tokens");
            active.calls++;
        } else if(active!=null && (kind=="task_complete" || kind=="turn_aborted")) {
            active.state=kind=="turn_aborted" ? "已中止" : "已完成";
            active.ms=Num(s,"duration_ms");
            active=null;
        }
    }
    public bool Read() {
        using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
            if(f.Length==offset) return false;
            if(f.Length<offset){offset=0; total=-1; active=null; rows.Clear();}
            f.Position=offset;
            // Commit only complete UTF-8 records. A writer may still be appending.
            byte[] buf=new byte[32768];
            using(var line=new MemoryStream()){
                int n;
                while((n=f.Read(buf,0,buf.Length))>0){
                    int start=0;
                    for(int j=0;j<n;j++){
                        if(buf[j]!=10)continue;
                        line.Write(buf,start,j-start);
                        Parse(Encoding.UTF8.GetString(line.GetBuffer(),0,(int)line.Length));
                        line.SetLength(0);
                        start=j+1;
                        offset=f.Position-n+start;
                    }
                    line.Write(buf,start,n-start);
                }
            }
        }
        return true;
    }
}



