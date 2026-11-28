using System;
using System.Threading;
using System.Collections.Generic;
using DotsScreen;
class BrowserRevocationChecks {
 static int Main(){try{
  var api=new CaptureApi(null);api.Enabled=false;
  for(int i=0;i<50;i++){
   var wrapper=(Dictionary<string,object>)CaptureApi.Json().DeserializeObject(CaptureApi.Json().Serialize(BrowserBridge.Call("browser_session",new Dictionary<string,object>{{"action","status"}},true)));
   var contents=(object[])wrapper["content"];
   var state=CaptureApi.Json().Deserialize<Dictionary<string,object>>((string)((Dictionary<string,object>)contents[0])["text"]);
   if(state.ContainsKey("manual")&&(bool)state["manual"]){Console.WriteLine("Master revocation propagated browser pause.");return 0;}
   Thread.Sleep(20);
  }throw new Exception("Browser pause was not propagated.");
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}}
}
