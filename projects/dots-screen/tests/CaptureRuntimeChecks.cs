using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using DotsScreen;
class CaptureRuntimeChecks {
 static void Check(bool v,string why){if(!v)throw new Exception(why);}
 static void Call(CaptureApi api,string action,bool persist){typeof(CaptureApi).GetMethod("Handle",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(api,new[]{(object)CaptureApi.Json().Serialize(new{operation="capture",action=action,persist=persist})});}
 [STAThread]static int Main(){AppSettings.Persistent=false;using(var engine=new CaptureEngine())using(var api=new CaptureApi(engine)){engine.SelectDisplay(Screen.PrimaryScreen);api.StopHands();Call(api,"pause",false);Check(api.Preferences.CaptureEnabled&&!engine.Running,"true/false runtime-only pause pair");Call(api,"start",false);Check(api.Preferences.CaptureEnabled&&engine.Running&&!api.InputEnabled,"Runtime start without Hands");Call(api,"pause",true);Check(!api.Preferences.CaptureEnabled&&!engine.Running,"Persistent pause still saves false");Call(api,"start",false);Check(!api.Preferences.CaptureEnabled&&engine.Running,"false/true pair is also supported");Call(api,"pause",false);Check(!api.Preferences.CaptureEnabled&&!engine.Running,"Runtime pause retains saved false");Console.WriteLine("PASS: capture preference and runtime state are independently restorable");}return 0;}
}
