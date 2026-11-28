using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;

namespace DotsScreen {
    public sealed class ActionCache:IDisposable {
        public Action<Dictionary<string,object>> ReviewRecord;
        readonly LocalSql db;readonly object gate=new object();
        long lastDesktopActionTicks;
        internal DateTime LastDesktopActionUtc { get { return new DateTime(Interlocked.Read(ref lastDesktopActionTicks),DateTimeKind.Utc); } }
        [ThreadStatic] public static Dictionary<string,object> Context;
        public const int Limit=200;
        public ActionCache(bool recover=true){
            string file=Environment.GetEnvironmentVariable("DOTS_BODY_ACTIONS_PATH");
            if(String.IsNullOrEmpty(file)){
                string isolated=Environment.GetEnvironmentVariable("DOTS_SCREEN_LIBRARY_PATH");
                file=String.IsNullOrEmpty(isolated)?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".dots-screen","actions.sqlite3"):isolated+".actions.sqlite3";
            }
            Directory.CreateDirectory(Path.GetDirectoryName(file));db=new LocalSql(file);
            db.Execute("PRAGMA auto_vacuum=INCREMENTAL");db.Execute("PRAGMA max_page_count=256");
            db.Execute("CREATE TABLE IF NOT EXISTS actions (id TEXT PRIMARY KEY, started TEXT NOT NULL, data TEXT NOT NULL)");
            if(recover)foreach(var row in Read())if((string)row["state"]=="in_progress"){row["state"]="interrupted_unknown";Write(row);}
        }
        public Dictionary<string,object> Begin(string action,string windowId,string frameId,int? textLength=null,Dictionary<string,object> details=null){
            var row=new Dictionary<string,object>{{"action_id",Guid.NewGuid().ToString("N")},{"source","hands"},{"action",action},{"window_id",windowId},{"source_frame_id",frameId},{"startedUtc",DateTime.UtcNow.ToString("o")},{"state","in_progress"}};
            if(action=="stop")row["record_kind"]="control_event";
            if(Context!=null)foreach(var p in Context)row[p.Key]=p.Value;
            if(textLength.HasValue)row["textLength"]=textLength.Value;
            if(details!=null)row["details"]=details;
            lock(gate)Write(row);if(ReviewRecord!=null)try{ReviewRecord(row);}catch(Exception e){ActivityArchive.Error=e.Message;}return row;
        }
        public void Finish(Dictionary<string,object> row,string state){
            lock(gate){
                var completed=DateTime.UtcNow;
                row["state"]=state;
                row["completedUtc"]=completed.ToString("o");
                object captionSubmitted;
                if(state=="submitted"||state=="focused"||state=="failed_or_uncertain"||
                    row.TryGetValue("caption_input_submitted",out captionSubmitted)&&Object.Equals(captionSubmitted,true))
                    Interlocked.Exchange(ref lastDesktopActionTicks,completed.Ticks);
                Write(row);
            }
            if(ReviewRecord!=null)try{ReviewRecord(row);}catch(Exception e){ActivityArchive.Error=e.Message;}
        }
        void Write(Dictionary<string,object> row){
            var compact=FlowJson.Obj(FlowJson.Copy(row));if(compact.ContainsKey("details")){var detail=FlowJson.Obj(compact["details"]);detail.Remove("submitted_steps");detail.Remove("step_records");}string data=CaptureApi.Json().Serialize(compact);if(data.Length>4096)throw new IOException("Action metadata exceeds its bounded size.");
            db.Execute("BEGIN IMMEDIATE");
            try{
                // Make room before allocating pages for a new row at the hard file limit.
                if(db.Strings("SELECT id FROM actions WHERE id=?",row["action_id"]).Count==0)
                    db.Execute("DELETE FROM actions WHERE id NOT IN (SELECT id FROM actions ORDER BY started DESC,id DESC LIMIT 199)");
                db.Execute("INSERT OR REPLACE INTO actions(id,started,data) VALUES(?,?,?)",row["action_id"],row["startedUtc"],data);
                db.Execute("COMMIT");
            }catch{try{db.Execute("ROLLBACK");}catch{}throw;}
            // Reclaim free pages rather than allowing repeated cache eviction to grow the file.
            db.Execute("PRAGMA incremental_vacuum");
        }
        public Dictionary<string,object>[] Read(string actionId=null){
            lock(gate){
                var rows=actionId==null?db.Strings("SELECT data FROM actions ORDER BY started,id"):
                    db.Strings("SELECT data FROM actions WHERE id=?",actionId);
                return rows.Select(value=>CaptureApi.Json().Deserialize<Dictionary<string,object>>(value)).ToArray();
            }
        }
        public void Dispose(){lock(gate)db.Dispose();}
    }
}
