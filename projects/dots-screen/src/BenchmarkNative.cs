using System;using System.IO;using System.Linq;using System.Diagnostics;using System.Collections.Generic;
namespace DotsScreen {
 public static partial class BenchmarkHarness {
  static readonly string ClockSession=Guid.NewGuid().ToString("N");
  static object Clock(){return new{session=ClockSession,ticks=Stopwatch.GetTimestamp().ToString(System.Globalization.CultureInfo.InvariantCulture),frequency=Stopwatch.Frequency};}
  public static void GuardTaskOperation(string operation,Dictionary<string,object> args=null){
   var active=Active();if(active==null||FlowJson.Str(active,"condition")!="native_c")return;
   if(operation=="benchmark"||operation=="status"||operation=="hands_stop"||operation=="body_session"&&args!=null&&FlowJson.Str(args,"action","status")=="status")return;
   throw new InvalidOperationException("NATIVE_C_TOOL_RESTRICTED: use the worker's native computer-use tools. Dots input, observation, workflow and knowledge tools are disabled in this trial. Coordinator benchmark lifecycle/evidence APIs remain available; this is not an OS sandbox.");
  }
  static double? Monotonic(object first,object last){
   if(first==null||last==null)return null;var a=FlowJson.Obj(first);var b=FlowJson.Obj(last);
   if(FlowJson.Str(a,"session")!=FlowJson.Str(b,"session")||Convert.ToInt64(a["frequency"])!=Convert.ToInt64(b["frequency"]))return null;
   long start=Int64.Parse((string)a["ticks"]),end=Int64.Parse((string)b["ticks"]);return end<start?(double?)null:(end-start)*1000.0/Convert.ToInt64(a["frequency"]);
  }
  static object CommonMeasurement(Dictionary<string,object> trial){
   var notes=FlowJson.Array(trial["notes"]).Cast<object>().Select(FlowJson.Obj).ToArray();
   var starts=notes.Where(n=>FlowJson.Str(n,"kind")=="worker_start").ToArray();var ends=notes.Where(n=>FlowJson.Str(n,"kind")=="worker_end").ToArray();
   var verify=notes.Where(n=>FlowJson.Str(n,"kind")=="verification_end").LastOrDefault();
   object start=starts.Length==1&&starts[0].ContainsKey("clock")?starts[0]["clock"]:null;
   object workerEnd=ends.Length==1&&ends[0].ContainsKey("clock")?ends[0]["clock"]:null;
   object verified=null;var artifact=LatestArtifact(trial);
   if(artifact!=null&&trial.ContainsKey("verified_artifacts")){var revision=FlowJson.Array(trial["verified_artifacts"]).Cast<object>().Select(FlowJson.Obj).LastOrDefault(v=>Convert.ToInt32(v["revision"])==Convert.ToInt32(artifact["revision"]));if(revision!=null&&revision.ContainsKey("clock"))verified=revision["clock"];}

   // A verification_end marker alone never certifies an artifact or an order.
   return new{clock="Coordinator/server monotonic clock, independent of Hands/Net input counters",worker_to_verified_ms=VerifiedCurrent(trial)?Monotonic(start,verified):null,worker_elapsed_ms=Monotonic(start,workerEnd),trial_begin_to_end_ms=Monotonic(trial.ContainsKey("begin_clock")?trial["begin_clock"]:null,trial.ContainsKey("end_clock")?trial["end_clock"]:null),worker_start_count=starts.Length,worker_end_count=ends.Length,verification_end_marker=verify,meaning="Use the same worker_start-through-verified boundary across A/B/C. Missing/duplicate worker markers or runtime restart makes the relevant monotonic duration unavailable; never infer missing spans. Provisioning/cleanup remain separately labelled."};
  }
  static object ExternalMeasurement(Dictionary<string,object> active,Dictionary<string,object> trial,Dictionary<string,object> args){
   string id=FlowJson.Name(FlowJson.Str(args,"measurement_id")),source=FlowJson.Str(args,"source");if(source==null||source.Length<1||source.Length>500)throw new ArgumentException("External measurement requires its explicit telemetry source (<=500 chars).");
   var metrics=FlowJson.Obj(args["metrics"]);FlowJson.Keys(metrics,"worker_dispatch_calls","observations","input_attempts","input_submissions","failures","guard_rejections","worker_elapsed_ms","tokens_input","tokens_output");if(metrics.Count==0)throw new ArgumentException("Provide measured fields only; omit unavailable telemetry.");
   foreach(var pair in metrics){double value=Convert.ToDouble(pair.Value,System.Globalization.CultureInfo.InvariantCulture);if(pair.Value==null||pair.Value is bool||pair.Value is string||Double.IsNaN(value)||Double.IsInfinity(value)||value<0||value>1e12||pair.Key!="worker_elapsed_ms"&&Math.Floor(value)!=value)throw new ArgumentException("External metrics must be bounded nonnegative numbers; counts must be integral.");}
   string fingerprint=Digest(CaptureApi.Json().Serialize(new{source=source,metrics=metrics.OrderBy(p=>p.Key,StringComparer.Ordinal).ToDictionary(p=>p.Key,p=>p.Value)}));
   var records=trial.ContainsKey("external_measurements")?FlowJson.Array(trial["external_measurements"]).Cast<object>().ToList():new List<object>();var prior=records.Select(FlowJson.Obj).FirstOrDefault(r=>FlowJson.Str(r,"measurement_id")==id);
   if(prior!=null){if(FlowJson.Str(prior,"fingerprint")!=fingerprint)throw new ArgumentException("MEASUREMENT_ID_REUSED with different telemetry.");return new{ok=true,replayed=true,measurement=prior};}
   if(records.Count>=20)throw new ArgumentException("External measurement history limit20; prior evidence preserved.");
   var record=new{measurement_id=id,source=source,metrics=metrics,fingerprint=fingerprint,recorded_utc=Stamp(),meaning="Explicit caller-supplied telemetry, not independently certified. Omitted metrics remain unmeasured. Attach source evidence separately."};records.Add(record);trial["external_measurements"]=records.ToArray();SaveTrial(active,trial);return new{ok=true,replayed=false,measurement=record};
  }
  static object WorkerTelemetry(Dictionary<string,object> trial){bool native=FlowJson.Str(trial,"condition")=="native_c";return new{condition=trial["condition"],native_c=native,external=trial.ContainsKey("external_measurements")?trial["external_measurements"]:new object[0],external_measured_fields=trial.ContainsKey("external_measurements")?FlowJson.Array(trial["external_measurements"]).Cast<object>().SelectMany(v=>FlowJson.Obj(FlowJson.Obj(v)["metrics"]).Keys).Distinct().OrderBy(k=>k).ToArray():new string[0],meaning=native?"Dots recorded task/input counts are NOT native worker counts. No external telemetry means unmeasured, never zero. Inspect each supplied metric/source; common wall time is reported separately.":"Dots counters cover instrumented harness calls only. External/native/model counts require explicit supported evidence."};}
  static void VerifyManifest(string root,object expected){string actual=CaptureApi.Json().Serialize(Manifest(root,true)),recorded=CaptureApi.Json().Serialize(expected);if(actual!=recorded)throw new InvalidOperationException("SOURCE_SNAPSHOT_CHANGED: source file set/hashes differ from its recorded manifest.");}
 }
}
