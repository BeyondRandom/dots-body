using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace DotsScreen {
    // Windows ships winsqlite3. All SQL values are bound parameters; one process owns the library.
    sealed class LocalSql : IDisposable {
        IntPtr db;
        [DllImport("winsqlite3", CallingConvention=CallingConvention.Cdecl, CharSet=CharSet.Unicode)] static extern int sqlite3_open16(string path,out IntPtr db);
        [DllImport("winsqlite3", CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
        [DllImport("winsqlite3", CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
        [DllImport("winsqlite3", CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db,byte[] sql,int length,out IntPtr statement,IntPtr tail);
        [DllImport("winsqlite3", CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_text(IntPtr s,int index,byte[] value,int bytes,IntPtr destroy);
        [DllImport("winsqlite3", CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_blob(IntPtr s,int index,byte[] value,int bytes,IntPtr destroy);
        [DllImport("winsqlite3", CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr s);
        [DllImport("winsqlite3", CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr s);
        [DllImport("winsqlite3", CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text16(IntPtr s,int column);
        [DllImport("winsqlite3", CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_blob(IntPtr s,int column);
        [DllImport("winsqlite3", CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_bytes(IntPtr s,int column);
        public LocalSql(string path){int result=sqlite3_open16(path,out db);if(result!=0){string error=Error;Dispose();throw new IOException(error);}}
        string Error{get{return db==IntPtr.Zero?"Could not open image library.":Marshal.PtrToStringUni(sqlite3_errmsg16(db));}}
        IntPtr Prepare(string sql,object[] values){IntPtr statement;byte[] query=Encoding.UTF8.GetBytes(sql+"\0");if(sqlite3_prepare_v2(db,query,-1,out statement,IntPtr.Zero)!=0)throw new IOException(Error);try{for(int i=0;i<values.Length;i++){byte[] bytes=values[i] as byte[];int result;if(bytes!=null)result=sqlite3_bind_blob(statement,i+1,bytes,bytes.Length,new IntPtr(-1));else{bytes=Encoding.UTF8.GetBytes(Convert.ToString(values[i],CultureInfo.InvariantCulture));result=sqlite3_bind_text(statement,i+1,bytes,bytes.Length,new IntPtr(-1));}if(result!=0)throw new IOException(Error);}return statement;}catch{sqlite3_finalize(statement);throw;}}
        public void Execute(string sql,params object[] values){IntPtr s=Prepare(sql,values);try{int result;do{result=sqlite3_step(s);}while(result==100);if(result!=101)throw new IOException(Error);}finally{sqlite3_finalize(s);}}
        public List<string> Strings(string sql,params object[] values){var rows=new List<string>();IntPtr s=Prepare(sql,values);try{int result;while((result=sqlite3_step(s))==100)rows.Add(Marshal.PtrToStringUni(sqlite3_column_text16(s,0)));if(result!=101)throw new IOException(Error);return rows;}finally{sqlite3_finalize(s);}}
        public byte[] Blob(string sql,params object[] values){IntPtr s=Prepare(sql,values);try{int result=sqlite3_step(s);if(result==101)return null;if(result!=100)throw new IOException(Error);int length=sqlite3_column_bytes(s,0);var bytes=new byte[length];Marshal.Copy(sqlite3_column_blob(s,0),bytes,0,length);return bytes;}finally{sqlite3_finalize(s);}}
        public void Dispose(){if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}}
    }
    public sealed class SavedEntry {
        public string SavedId,Label,Reason,SavedUtc,ExpiresUtc;
        public bool Pinned;
        public long Bytes;
        public string FrameId,CapturedUtc,CapturedLocal,TimeZoneId,CaptureCompletedUtc,Display;
        public int X,Y,Width,Height;
        public long CaptureMilliseconds;
        public Frame Restore(byte[] jpeg){return new Frame(new Rectangle(X,Y,Width,Height),Display,jpeg,CaptureMilliseconds,DateTime.Parse(CapturedUtc,null,DateTimeStyles.RoundtripKind),DateTime.Parse(CaptureCompletedUtc,null,DateTimeStyles.RoundtripKind),FrameId,CapturedLocal,TimeZoneId);}
        public object Metadata(){return new{saved_id=SavedId,label=Label,reason=Reason,pinned=Pinned,savedUtc=SavedUtc,expiresUtc=ExpiresUtc,bytes=Bytes,
            original=new{id=FrameId,capturedUtc=CapturedUtc,capturedLocal=CapturedLocal,timeZoneId=TimeZoneId,display=Display,x=X,y=Y,width=Width,height=Height},
            view=new{tool="screen_saved_view",arguments=new{saved_id=SavedId}},historical=true};}
    }
    public sealed partial class SavedLibrary : IDisposable {
        readonly object gate=new object();readonly LocalSql db;readonly Func<DateTime> utcNow;
        public readonly string Path;
        public int MaxImages{get;private set;}public long MaxBytes{get;private set;}
        public static string DefaultPath{get{return Environment.GetEnvironmentVariable("DOTS_SCREEN_LIBRARY_PATH")??System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".dots-screen","library.sqlite3");}}
        public SavedLibrary(string path,Func<DateTime> clock=null){utcNow=clock??(()=>DateTime.UtcNow);Path=System.IO.Path.GetFullPath(path);Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));db=new LocalSql(Path);
            db.Execute("PRAGMA secure_delete=ON");db.Execute("PRAGMA auto_vacuum=FULL");db.Execute("CREATE TABLE IF NOT EXISTS images(id TEXT PRIMARY KEY, metadata TEXT NOT NULL, jpeg BLOB NOT NULL)");db.Execute("CREATE TABLE IF NOT EXISTS settings(id INTEGER PRIMARY KEY CHECK(id=1), maxImages INTEGER NOT NULL,maxBytes INTEGER NOT NULL)");
            db.Execute("CREATE TABLE IF NOT EXISTS reference_images(id TEXT PRIMARY KEY, metadata TEXT NOT NULL, jpeg BLOB NOT NULL)");
            db.Execute("INSERT OR IGNORE INTO settings VALUES(1,100,262144000)");
            MaxImages=int.Parse(db.Strings("SELECT maxImages FROM settings WHERE id=1")[0]);MaxBytes=long.Parse(db.Strings("SELECT maxBytes FROM settings WHERE id=1")[0]);PruneExpired();}
        List<SavedEntry> All(){return db.Strings("SELECT metadata FROM images ORDER BY rowid DESC").Select(s=>CaptureApi.Json().Deserialize<SavedEntry>(s)).ToList();}
        static void ValidateId(string id){Guid parsed;if(id==null||!Guid.TryParseExact(id,"N",out parsed))throw new ArgumentException("saved_id must be an exact 32-character ID returned by the saved library.");}
        static string Clean(string value,int limit,string name){value=value??"";if(value.Length>limit||value.Any(c=>char.IsControl(c)&&c!='\n'&&c!='\r'&&c!='\t'))throw new ArgumentException(name+" is too long or contains invalid control characters.");return value.Trim();}
        void DeleteInternal(string id){db.Execute("DELETE FROM images WHERE id=?",id);}
        void PruneExpired(){string now=utcNow().ToString("o");foreach(var item in All().Where(i=>!i.Pinned&&i.ExpiresUtc!=null&&string.CompareOrdinal(i.ExpiresUtc,now)<=0))DeleteInternal(item.SavedId);}
        public SavedEntry[] List(){lock(gate){PruneExpired();return All().ToArray();}}
        public object Status(){lock(gate){var entries=List();return new{count=entries.Length,imageBytes=entries.Sum(i=>i.Bytes),maxImages=MaxImages,maxImageBytes=MaxBytes,pinned=entries.Count(i=>i.Pinned),temporaryExpiryHours=24,
            policy="Temporary saves expire after 24h. Oldest unpinned saves may be evicted to fit new saves. Pinned saves are never evicted; a full pinned library fails. Limits cover original image bytes; SQLite metadata adds small overhead."};}}
        List<string> MakeRoom(List<SavedEntry> items,int extraCount,long extraBytes,int countLimit,long byteLimit){var removed=new List<string>();foreach(var item in items.Where(i=>!i.Pinned).OrderBy(i=>i.SavedUtc)){if(items.Count-removed.Count+extraCount<=countLimit&&items.Where(i=>!removed.Contains(i.SavedId)).Sum(i=>i.Bytes)+extraBytes<=byteLimit)break;DeleteInternal(item.SavedId);removed.Add(item.SavedId);}if(items.Count-removed.Count+extraCount>countLimit||items.Where(i=>!removed.Contains(i.SavedId)).Sum(i=>i.Bytes)+extraBytes>byteLimit)throw new InvalidOperationException("Saved library full. Remove or unpin saved images, or increase limits in the UI. Pinned images were not removed.");return removed;}
        public object Save(Frame frame,string label,string reason,bool pinned){lock(gate){PruneExpired();label=Clean(label,120,"label");reason=Clean(reason,500,"reason");if(frame.Jpeg.LongLength>MaxBytes)throw new InvalidOperationException("This original image exceeds the saved library byte limit.");var now=utcNow();var item=new SavedEntry{SavedId=Guid.NewGuid().ToString("N"),Label=label.Length==0?"Capture "+frame.LocalTime:label,Reason=reason,Pinned=pinned,SavedUtc=now.ToString("o"),ExpiresUtc=pinned?null:now.AddHours(24).ToString("o"),Bytes=frame.Jpeg.LongLength,FrameId=frame.Id,CapturedUtc=frame.CapturedUtc.ToString("o"),CaptureCompletedUtc=frame.CaptureCompletedUtc.ToString("o"),CapturedLocal=frame.LocalTime,TimeZoneId=frame.TimeZoneId,Display=frame.Display,X=frame.Bounds.X,Y=frame.Bounds.Y,Width=frame.Bounds.Width,Height=frame.Bounds.Height,CaptureMilliseconds=frame.CaptureMilliseconds};
            db.Execute("BEGIN IMMEDIATE");try{var removed=MakeRoom(All(),1,item.Bytes,MaxImages,MaxBytes);db.Execute("INSERT INTO images VALUES(?,?,?)",item.SavedId,CaptureApi.Json().Serialize(item),frame.Jpeg);db.Execute("COMMIT");return new{item=item.Metadata(),evictedSavedIds=removed.ToArray()};}catch{db.Execute("ROLLBACK");throw;}}}
        public SavedEntry Get(string id){lock(gate){ValidateId(id);PruneExpired();var item=All().FirstOrDefault(i=>i.SavedId==id);if(item==null)throw new ArgumentException("Saved image expired, was removed, or is unknown. No substitute was returned.");return item;}}
        public Frame Frame(string id){lock(gate){var item=Get(id);byte[] bytes=db.Blob("SELECT jpeg FROM images WHERE id=?",id);if(bytes==null)throw new IOException("Saved original is unavailable.");return item.Restore(bytes);}}
        public object Update(string id,string label,string reason,bool? pinned){lock(gate){var item=Get(id);if(label!=null)item.Label=Clean(label,120,"label");if(reason!=null)item.Reason=Clean(reason,500,"reason");if(pinned.HasValue){item.Pinned=pinned.Value;item.ExpiresUtc=item.Pinned?null:utcNow().AddHours(24).ToString("o");}db.Execute("UPDATE images SET metadata=? WHERE id=?",CaptureApi.Json().Serialize(item),id);return item.Metadata();}}
        public void Delete(string id){lock(gate){Get(id);DeleteInternal(id);}}
        public object Configure(int count,long bytes){if(count<1||count>500||bytes<10L*1024*1024||bytes>1024L*1024*1024)throw new ArgumentException("Limits must be 1–500 images and 10–1024 MiB.");lock(gate){PruneExpired();db.Execute("BEGIN IMMEDIATE");try{var removed=MakeRoom(All(),0,0,count,bytes);db.Execute("UPDATE settings SET maxImages=?,maxBytes=? WHERE id=1",count,bytes);db.Execute("COMMIT");MaxImages=count;MaxBytes=bytes;return new{evictedSavedIds=removed.ToArray()};}catch{db.Execute("ROLLBACK");throw;}}}
        public void Dispose(){lock(gate)db.Dispose();}
    }
}
