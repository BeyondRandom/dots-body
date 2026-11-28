using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using DotsScreen;
class BrowserEmbeddingChecks {
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out NativeRect rect);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct NativeRect {public int Left,Top,Right,Bottom;}
    static void Fits(NativeBrowserHost host){NativeRect rect;if(!GetWindowRect(host.BrowserHandle,out rect))throw new Exception("No native browser rectangle");var expected=host.RectangleToScreen(host.ClientRectangle);if(Math.Abs(rect.Left-expected.Left)>2||Math.Abs(rect.Top-expected.Top)>2||Math.Abs(rect.Right-expected.Right)>2||Math.Abs(rect.Bottom-expected.Bottom)>2)throw new Exception("Browser child does not fit host: "+CaptureApi.Json().Serialize(new{actual=rect,expected}));}
    static IEnumerable<Control> All(Control parent){foreach(Control child in parent.Controls){yield return child;foreach(var nested in All(child))yield return nested;}}
    static Dictionary<string,object> Data(object result){var wrapper=(Dictionary<string,object>)CaptureApi.Json().DeserializeObject(CaptureApi.Json().Serialize(result));var content=(object[])wrapper["content"];var data=(Dictionary<string,object>)CaptureApi.Json().DeserializeObject((string)((Dictionary<string,object>)content[0])["text"]);if(!(bool)data["ok"])throw new Exception(CaptureApi.Json().Serialize(data));return data;}
    static async Task<Dictionary<string,object>> Call(string name,Dictionary<string,object> args){return Data(await Task.Run(()=>BrowserBridge.Call(name,args)));}
    [STAThread] static void Main(string[] args){
        SetProcessDPIAware();Application.EnableVisualStyles();AppSettings.Persistent=false;var engine=new CaptureEngine();var api=new CaptureApi(engine);var form=new MainForm(engine,api);bool passed=false;Exception failure=null;
        form.Shown+=async delegate{
            try{
                Console.WriteLine("STAGE connect");engine.Start();api.Start();
                var browser=All(form).OfType<ActionButton>().First(b=>b.Text=="Browser");browser.PerformClick();
                var host=All(form).OfType<NativeBrowserHost>().Single();
                for(int i=0;i<120&&!host.IsDocked;i++)await Task.Delay(100);
                if(!host.IsDocked)throw new Exception("Browser did not embed: "+String.Join(" | ",All(form).OfType<Label>().Select(l=>l.Text)));
                var state=await Call("browser_session",new Dictionary<string,object>{{"action","status"}});if((string)state["presentation"]!="embedded")throw new Exception("Wrong browser presentation state");string session=(string)state["session_id"];
                await Call("browser_session",new Dictionary<string,object>{{"action","resume"}});
                var opened=await Call("browser_session",new Dictionary<string,object>{{"action","open"},{"url",args[0]}});string tab=(string)opened["tab_id"];
                var observation=await Call("browser_observe",new Dictionary<string,object>{{"tab_id",tab}});
                var button=((object[])observation["elements"]).Cast<Dictionary<string,object>>().First(e=>(string)e["name"]=="Embed test");
                // Agent input must bring the Browser tab back from Vision before acting.
                Console.WriteLine("STAGE Vision recovery");All(form).OfType<ActionButton>().First(b=>b.Text=="Vision").PerformClick();
                bool stale=false;try{await Call("browser_action",new Dictionary<string,object>{{"session_id",session},{"tab_id",tab},{"observation_id",observation["observation_id"]},{"ref",button["ref"]},{"action_id",Guid.NewGuid().ToString()},{"action","click"}});}
                catch(Exception error){if(!error.Message.Contains("STALE_REFERENCE"))throw;stale=true;}
                if(stale){
                    // Hiding/showing a native child can change AX focus. Honour the
                    // stale guard and acquire a new observation before new input.
                    observation=await Call("browser_observe",new Dictionary<string,object>{{"tab_id",tab}});
                    button=((object[])observation["elements"]).Cast<Dictionary<string,object>>().First(e=>(string)e["name"]=="Embed test");
                    await Call("browser_action",new Dictionary<string,object>{{"session_id",session},{"tab_id",tab},{"observation_id",observation["observation_id"]},{"ref",button["ref"]},{"action_id",Guid.NewGuid().ToString()},{"action","click"}});
                }
                var verified=await Call("browser_observe",new Dictionary<string,object>{{"tab_id",tab}});if(!((string)verified["visible_text"]).Contains("Embedded click passed"))throw new Exception("Embedded CDP click did not reach the actual page");
                if(!host.Visible||!host.IsDocked)throw new Exception("Agent did not restore visible embedded tab");
                var displays=new List<object>();
                foreach(var display in Screen.AllScreens){Console.WriteLine("STAGE display "+display.DeviceName);
                    form.WindowState=FormWindowState.Normal;form.Bounds=new Rectangle(display.WorkingArea.Left+40,display.WorkingArea.Top+40,1180,960);await Task.Delay(650);Fits(host);
                    var current=await Call("browser_observe",new Dictionary<string,object>{{"tab_id",tab}});
                    var target=((object[])current["elements"]).Cast<Dictionary<string,object>>().First(e=>(string)e["name"]=="Embed test");
                    var request=new Dictionary<string,object>((Dictionary<string,object>)target["target"]);request["action"]="click";request["action_id"]=Guid.NewGuid().ToString();await Call("browser_action",request);
                    var result=await Call("browser_observe",new Dictionary<string,object>{{"tab_id",tab}});if((string)current["visible_text"]==(string)result["visible_text"]||!((string)result["visible_text"]).Contains("Embedded click passed"))throw new Exception("Page input failed on "+display.DeviceName);
                    var image=await Call("browser_view",new Dictionary<string,object>{{"tab_id",tab},{"max_edge",1280}});
                    displays.Add(new{display=display.DeviceName,bounds=display.Bounds,parentDpi=GetDpiForWindow(host.Handle),browserDpi=GetDpiForWindow(host.BrowserHandle),viewport=result["viewport"],sourceSize=image["sourceSize"],passed=true});
                    form.WindowState=FormWindowState.Maximized;await Task.Delay(250);Fits(host);form.WindowState=FormWindowState.Minimized;await Task.Delay(200);form.WindowState=FormWindowState.Normal;await Task.Delay(350);Fits(host);
                }
                System.IO.File.WriteAllText(args[1]+".displays.json",CaptureApi.Json().Serialize(new{passed=true,at=DateTime.UtcNow,displays,scope="Connected displays; actual native host fit, semantic input, native image, maximize/minimize/restore. No hotplug/sleep/signin claim."}));
                form.Size=new Size(1180,960);await Task.Delay(350);
                using(var proof=new Bitmap(form.Width,form.Height)){using(var g=Graphics.FromImage(proof))g.CopyFromScreen(form.Location,Point.Empty,proof.Size);proof.Save(args[1],ImageFormat.Png);}
                var panel=All(form).OfType<BrowserPanel>().Single();await panel.Undock();if(host.IsDocked)throw new Exception("Undock failed");await Task.Delay(2800);if(host.IsDocked)throw new Exception("User's standalone choice was undone by polling");
                await panel.Connect(true);if(!host.IsDocked)throw new Exception("Reconnect did not embed the same browser");
                var again=await Call("browser_session",new Dictionary<string,object>{{"action","status"}});if((string)again["session_id"]!=session)throw new Exception("Embedding lost the browser session");
                await Call("browser_session",new Dictionary<string,object>{{"action","close"},{"tab_id",tab}});
                passed=true;Console.WriteLine("PASS: installed browser embedded inside real Dots Body tab; actual page click through agent bridge; tab visibility recovery; resize; explicit undock/reconnect preserves session.");
            }catch(Exception error){failure=error;Console.WriteLine(error.ToString());}
            finally{form.Dispose();api.Dispose();engine.Dispose();Application.ExitThread();}
        };
        Application.Run(form);if(!passed)Environment.Exit(1);
    }
}
