using System;
using System.IO;
using System.Collections.Generic;
using System.Windows.Forms;
using DotsScreen;
class PersistentSettingsChecks {
 static void Check(bool yes,string why){if(!yes)throw new Exception(why);}
 static Dictionary<string,object> Data(object value){return (Dictionary<string,object>)CaptureApi.Json().DeserializeObject(CaptureApi.Json().Serialize(value));}
 [STAThread]static int Main(){string dir=Path.Combine(Path.GetTempPath(),"dots-preferences-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);Environment.SetEnvironmentVariable("DOTS_BODY_SETTINGS_PATH",Path.Combine(dir,"settings.json"));Environment.SetEnvironmentVariable("DOTS_SCREEN_LIBRARY_PATH",Path.Combine(dir,"library.sqlite3"));AppSettings.Persistent=true;
 try{
  using(var engine=new CaptureEngine())using(var api=new CaptureApi(engine)){
   engine.SelectDisplay(Screen.PrimaryScreen);api.StopHands();
   api.BodySettings(new Dictionary<string,object>{{"scope","app"},{"action","update"},{"agent_access",false},{"window_focus_enabled",false},{"capture_enabled",false},{"hands_timeout_seconds",37},{"display_id",Screen.PrimaryScreen.DeviceName}});
   var saved=AppSettings.Load();Check(!saved.AllowAgent&&!saved.AllowWindowFocus&&!saved.CaptureEnabled&&saved.HandsTimeoutSeconds==37&&!saved.AllowInput,"App preferences saved with input disarmed");
   var state=Data(api.BodySettings(new Dictionary<string,object>{{"scope","app"},{"action","get"}}));Check(!(bool)((Dictionary<string,object>)state["app"])["agent_access"],"Settings readable while app access is disabled");
   api.BodySettings(new Dictionary<string,object>{{"scope","app"},{"action","update"},{"agent_access",true},{"window_focus_enabled",true}});Check(api.Enabled&&!api.InputEnabled&&!engine.Running,"Re-enable access without arming Hands or restarting paused capture");
   bool rejected=false;try{api.BodySettings(new Dictionary<string,object>{{"scope","app"},{"action","update"},{"agent_access",false},{"hands_timeout_seconds",0}});}catch(ArgumentException){rejected=true;}Check(rejected&&api.Enabled,"Reject invalid update before changing access");
   api.ControlHands("configure",73);Check(AppSettings.Load().HandsTimeoutSeconds==73&&!api.InputEnabled,"Existing Hands configure persists without arming");
   api.BodySettings(new Dictionary<string,object>{{"scope","library"},{"action","update"},{"max_saved_images",101},{"saved_memory_mib",251}});
  }
  using(var engine=new CaptureEngine())using(var api=new CaptureApi(engine)){
   var prefs=api.Preferences;Check(prefs.HandsTimeoutSeconds==73&&!prefs.CaptureEnabled&&prefs.SelectedDisplay==Screen.PrimaryScreen.DeviceName,"New API instance reloads persisted app preferences");Check(api.Library.MaxImages==101&&api.Library.MaxBytes==251L*1048576,"Library quotas survive reopen");
  }
  File.WriteAllText(AppSettings.SettingsPath,"{\"AllowAgent\":true,\"Retention\":300,\"OutputEdge\":1280}");var legacy=AppSettings.Load();Check(legacy.OutputEdge==1280&&legacy.CaptureEnabled&&legacy.HandsTimeoutSeconds==120,"Legacy settings migration retains choices and supplies new defaults");
  Console.WriteLine("PASS: app settings persistence/reload, explicit access disable/re-enable, no input arming, invalid update rejection, timeout persistence, library quotas and legacy migration");return 0;
 }finally{try{Directory.Delete(dir,true);}catch{}}}
}
