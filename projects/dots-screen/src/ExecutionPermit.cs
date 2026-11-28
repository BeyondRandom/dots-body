using System;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
namespace DotsScreen {
 // A caller-approved bounded action lifetime, never a claim that old pixels are fresh.
 public sealed class ExecutionPermit {
  public string Policy; public Frame Observation; public DesktopWindow Window; public Rectangle Region;
  internal LocalRevalidation Local;
  public DateTime ExpiresUtc; public int MaxBatchMs;
  public static ExecutionPermit Create(Dictionary<string,object> spec,Frame frame,WindowCatalog catalog){
   FlowJson.Keys(spec,"policy","window_id","lifetime_ms","region");
   if(!spec.ContainsKey("policy"))throw new ArgumentException("Execution authorization requires policy");
   string policy=FlowJson.Str(spec,"policy");bool desktop=policy=="desktop_activity";bool activity=policy=="bounded_activity"||desktop;
   if(activity&&!desktop)policy="stable_surface";
   if(!activity&&!spec.ContainsKey("lifetime_ms"))throw new ArgumentException("Execution authorization requires lifetime_ms");
   if(policy!="stable_surface"&&policy!="live_control"&&policy!="static_target"&&!desktop)throw new ArgumentException("Policy must be bounded_activity, desktop_activity, static_target, stable_surface or live_control; omit execution for fresh_observation.");
   if(frame==null||DateTime.UtcNow<frame.CapturedUtc||(DateTime.UtcNow-frame.CapturedUtc).TotalSeconds>300)throw new ArgumentException("Explicit authorization requires an available inspected observation no older than300s.");
   if(desktop&&spec.ContainsKey("window_id"))throw new ArgumentException("desktop_activity spans foreground transitions; omit window_id and supply an explicit display region.");
   var window=spec.ContainsKey("window_id")?catalog.RefreshForInput(catalog.Resolve(FlowJson.Str(spec,"window_id"))):null;
   if(window==null&&policy!="static_target"&&!desktop)throw new ArgumentException("This execution policy requires window_id.");
   var allowedRegion=window==null?frame.Bounds:Rectangle.Intersect(window.Bounds,frame.Bounds);
   var region=allowedRegion;
   if(spec.ContainsKey("region")){var r=FlowJson.Obj(spec["region"]);FlowJson.Keys(r,"x","y","width","height");foreach(string key in new[]{"x","y","width","height"})if(!r.ContainsKey(key))throw new ArgumentException("Execution region requires "+key);region=new Rectangle(FlowJson.Int(r,"x",0,-100000,100000),FlowJson.Int(r,"y",0,-100000,100000),FlowJson.Int(r,"width",0,1,100000),FlowJson.Int(r,"height",0,1,100000));}
   if(region.Width<=0||region.Height<=0||!allowedRegion.Contains(region))
    throw RegionError("Execution region must lie within the observed display and selected window.",allowedRegion,window,policy);
   if(((policy=="stable_surface"&&!activity)||policy=="static_target"||desktop)&&!spec.ContainsKey("region"))
    throw RegionError(policy+" requires an explicit region.",allowedRegion,window,policy);
   int limit=policy=="live_control"?5000:policy=="static_target"?60000:ObservationLifetime.Milliseconds;
   var permit=new ExecutionPermit{Policy=policy,Observation=frame,Window=window,Region=region,ExpiresUtc=DateTime.UtcNow.AddMilliseconds(FlowJson.Int(spec,"lifetime_ms",activity?ObservationLifetime.Milliseconds:limit,100,limit)),MaxBatchMs=(policy=="stable_surface"||desktop)?8000:2000};
   if(policy=="static_target")permit.Local=LocalRevalidation.Create(frame,region);permit.Check(catalog);return permit;
  }
  static ArgumentException RegionError(string message,Rectangle allowed,DesktopWindow window,string policy){
   var error=new ArgumentException(message);
   error.Data["input_submitted"]=false;
   error.Data["target_check"]=CaptureApi.Json().Serialize(new{code="invalid_execution_region",
    allowable_desktop_region=allowed.Width>0&&allowed.Height>0?ImageRenderer.Rect(allowed):null,
    next_step=window!=null&&policy=="stable_surface"?"For the exact observed window, bounded_activity can use its intersection with the display when you omit region. Otherwise supply a smaller region.":"Choose a region inside the allowed desktop rectangle."});
   return error;
  }
  public void Check(WindowCatalog catalog){CheckedWindow(catalog);}
  internal DesktopWindow CheckedWindow(WindowCatalog catalog){
   if(DateTime.UtcNow>=ExpiresUtc)throw new InvalidOperationException("Execution authorization expired.");
   var screen=Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==Observation.Display);
   if(screen==null||screen.Bounds!=Observation.Bounds)throw new InvalidOperationException("Authorized display layout changed.");
   if(Local!=null){Local.CheckSurface();return null;}
   if(Policy=="desktop_activity")return null;
   var current=catalog.RefreshForInput(Window);
   if(current.Minimized||!current.Foreground||current.Bounds!=Window.Bounds)throw new InvalidOperationException("Authorized window moved, minimized or lost foreground. Reobserve and explicitly renew.");
   return current;
  }
  public void Budget(WindowCatalog catalog,int duration){Check(catalog);if(Local!=null&&Local.Consumed)throw new InvalidOperationException("static_target is single-action; inspect and renew the pending step.");if(duration>MaxBatchMs||DateTime.UtcNow.AddMilliseconds(duration)>=ExpiresUtc)throw new InvalidOperationException("Batch exceeds remaining execution lifetime or policy batch limit.");}
  internal bool SpansDesktop { get { return Policy=="desktop_activity"; } }
  public bool PreservesSettlingWait(int milliseconds){return (Policy=="stable_surface"||SpansDesktop)&&milliseconds<=2000;}
  public void Point(Point point){
   if(!Region.Contains(point)){
    var error=new InvalidOperationException("Mapped desktop point ("+point.X+", "+point.Y+") is outside the authorized execution region.");
    error.Data["target_check"]=CaptureApi.Json().Serialize(new{code="outside_execution_region",desktop_point=new{x=point.X,y=point.Y},region=ImageRenderer.Rect(Region),
     next_step="Use physical desktop pixels for an explicit region. For same-window toolbar and canvas actions, bounded_activity can use the whole window without a region."});
    throw error;
   }
   if(Local!=null)Local.Point(point);
  }
  internal void BeginAction(string action,int count,Action guard,int duration){if(Local==null)return;if(count!=1||!new[]{"click","double_click","move","hold","scroll"}.Contains(action))throw new InvalidOperationException("static_target accepts one pointer control action; use canvas/live authorization for strokes, drags or keyboard input.");Local.Begin(guard);if(DateTime.UtcNow.AddMilliseconds(duration)>=ExpiresUtc)throw new InvalidOperationException("Execution lifetime insufficient after local validation; reobserve and renew.");}
  public object Metadata(){return new{policy=Policy,observation_frame_id=Observation.Id,observation_captured_utc=Observation.CapturedUtc.ToString("o"),window_id=Window==null?null:Window.Id,local_revalidation=Local==null?null:Local.Metadata(),region=ImageRenderer.Rect(Region),expires_utc=ExpiresUtc.ToString("o"),remaining_ms=Math.Max(0,(ExpiresUtc-DateTime.UtcNow).TotalMilliseconds),max_batch_ms=MaxBatchMs,meaning=Local!=null?"One static pointer action, locally compared to original inspected pixels. Exact target only; no model call, retarget or source renewal.":"Explicit bounded authorization; moving pixels are expected. This does not assert unchanged UI, fresh observation or game success."};}
 }
}
