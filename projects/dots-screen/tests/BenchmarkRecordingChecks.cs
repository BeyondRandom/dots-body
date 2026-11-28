using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DotsScreen;

class BenchmarkRecordingChecks {
    static Dictionary<string,object> Map(object row) { return FlowJson.Obj(FlowJson.Copy(row)); }
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

    static Dictionary<string,object> Request(string action, params object[] fields) {
        var args = new Dictionary<string,object> { {"action", action}, {"study_id", "archive-check"} };
        for (int i=0; i<fields.Length; i+=2) args.Add((string)fields[i], fields[i+1]);
        return Map(BenchmarkHarness.Request(args));
    }

    static Dictionary<string,object> Row(string id, DateTime start, string state, string source="browser") {
        return new Dictionary<string,object> {
            {"source", source}, {"action_id",id}, {"startedUtc",start.ToString("o")}, {"action","click"}, {"state",state}
        };
    }

    static Dictionary<string,object>[] Records(string trial) {
        return Directory.EnumerateFiles(Path.Combine(trial,"records"),"*.json").Select(path=>
            CaptureApi.Json().Deserialize<Dictionary<string,object>>(File.ReadAllText(path))).ToArray();
    }

    static void Recording() {
        Request("create", "domain", "browser", "protocol", new Dictionary<string,object>());
        Request("begin", "trial_id", "fixture", "condition", "baseline");
        string trial = FlowJson.Str(BenchmarkHarness.Active(), "trial_path");
        DateTime now = DateTime.UtcNow;
        string chunks = Path.Combine(ActivitySettings.Root,"browser","records");
        string chunk = Path.Combine(chunks, ActivityArchive.Chunk(now)+".json");
        Directory.CreateDirectory(chunks);
        var row=Row("browser-first",now,"in_progress");
        var previous=Row("outside-trial",now.AddMinutes(-1),"submitted");
        var evidence=new ActivityArchive("browser").Image(new byte[]{1,2,3},"fixture-frame",now,"fixture-tab");
        row["evidence"]=new[]{evidence};
        FlowJson.Write(chunk,new[]{row,previous});
        string handsDir=Path.Combine(ActivitySettings.Root,"hands","records");
        Directory.CreateDirectory(handsDir);
        File.WriteAllText(Path.Combine(handsDir,Path.GetFileName(chunk)),"unreadable hand archive");

        McpEntry.InvokeLocalV1("tools/call", new Dictionary<string,object>{{"name","body_changelog"}});
        Check(Records(trial).All(record=>FlowJson.Str(record,"source")!="browser"),"A non-browser dispatch imported activity");
        BenchmarkHarness.Refresh();
        var browser = Records(trial).Where(record=>FlowJson.Str(record,"source")=="browser").Single();
        Check(FlowJson.Str(browser,"action_id")=="browser-first","Imported a record outside the trial");
        Check(!File.Exists(Path.Combine(trial,"coverage.json")),"An unrelated archive source prevented browser import");
        string retained = Directory.EnumerateFiles(Path.Combine(trial,"evidence"),"*.jpg").Single();
        Check(File.ReadAllBytes(retained).SequenceEqual(new byte[]{1,2,3}),"First import did not retain its exact image");
        string cursor=Path.Combine(trial,"browser-import.json");
        DateTime cursorTime=File.GetLastWriteTimeUtc(cursor);
        BenchmarkHarness.Refresh();
        Check(File.GetLastWriteTimeUtc(cursor)==cursorTime,"An unchanged archive rewrote the import cursor");

        File.Delete(ActivityArchive.EvidenceFile(FlowJson.Str(evidence,"evidence_id")));
        row["state"]="submitted";
        row["completedUtc"]=DateTime.UtcNow.ToString("o");
        FlowJson.Write(chunk,new[]{row});
        File.SetLastWriteTimeUtc(chunk,DateTime.UtcNow.AddSeconds(1));
        BenchmarkHarness.Refresh();
        browser=Records(trial).Where(record=>FlowJson.Str(record,"source")=="browser").Single();
        Check(FlowJson.Str(browser,"state")=="submitted","Modified browser chunk did not update its existing record");
        Check(!File.Exists(Path.Combine(trial,"coverage.json")) && File.Exists(retained),"Evicted original invalidated an already-retained image");

        var atLimit=Row("quota-update",DateTime.UtcNow,"in_progress","flow");
        atLimit["note"]=new string('x',256);
        BenchmarkHarness.Record(atLimit);
        string directory=Path.Combine(trial,"records");
        long fill=32*1024*1024-Directory.EnumerateFiles(directory,"*.json").Sum(path=>new FileInfo(path).Length);
        string filler=Path.Combine(directory,"filler.json");
        using(var file=File.Create(filler))file.SetLength(fill);
        atLimit["state"]="completed";
        atLimit["note"]="compact";
        BenchmarkHarness.Record(atLimit);
        var overLimit=Row("past-limit",DateTime.UtcNow,"in_progress","flow");
        overLimit["note"]=new string('x',512);
        BenchmarkHarness.Record(overLimit);
        File.Delete(filler);
        var records=Records(trial);
        Check(FlowJson.Str(records.Single(record=>FlowJson.Str(record,"action_id")=="quota-update"),"state")=="completed",
            "Replacing an existing record counted its full size against the quota");
        Check(!records.Any(record=>FlowJson.Str(record,"action_id")=="past-limit"),"An additional record exceeded the quota");

        DateTime later=DateTime.UtcNow;
        var last=Row("browser-last",later,"submitted");
        last["completedUtc"]=later.ToString("o");
        FlowJson.Write(Path.Combine(chunks,ActivityArchive.Chunk(later)+".json"),new[]{row,last});
        Request("end","trial_id","fixture");
        Check(Records(trial).Any(record=>FlowJson.Str(record,"action_id")=="browser-last"),"Ending the trial missed the last browser activity");
    }

    static int Main() {
        string root=Path.Combine(Path.GetTempPath(),"dots-benchmark-recording-"+Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("DOTS_BODY_AUTOMATIONS_PATH",Path.Combine(root,"owner"));
        Environment.SetEnvironmentVariable("DOTS_BODY_ACTIVITY_PATH",Path.Combine(root,"activity"));
        Environment.SetEnvironmentVariable("DOTS_BODY_BENCHMARK_PATH",Path.Combine(root,"benchmarks"));
        try {
            Recording();
            Console.WriteLine("PASS: browser-only import, skipped unchanged chunks, late updates, preserved images, quota replacement and final drain.");
            return 0;
        } catch(Exception error) {
            Console.Error.WriteLine(error);
            return 1;
        } finally {
            if(Directory.Exists(root)) Directory.Delete(root,true);
        }
    }
}
