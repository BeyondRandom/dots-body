using System;using System.IO;using System.Linq;using System.Drawing;using System.Drawing.Imaging;using System.Collections.Generic;
namespace DotsScreen {
 // Small, bounded diagnostic crops, separate from saved workflow/function storage.
 internal sealed class LocalComparisonEvidence {
  static readonly object gate=new object();
  internal static string Root {get{return Path.Combine(ActivitySettings.Root,"local-comparisons");}}
  internal readonly string DirectoryPath;
  internal LocalComparisonEvidence(){lock(gate){Directory.CreateDirectory(Root);var dirs=new DirectoryInfo(Root).GetDirectories().OrderBy(d=>d.CreationTimeUtc).ToList();long bytes=dirs.Sum(d=>d.GetFiles().Sum(f=>f.Length));while(dirs.Count>=128||bytes>60L*1024*1024){if(dirs.Count==0)break;var d=dirs[0];bytes-=d.GetFiles().Sum(f=>f.Length);if(!d.FullName.StartsWith(Path.GetFullPath(Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Unsafe cache directory.");d.Delete(true);dirs.RemoveAt(0);}DirectoryPath=Path.Combine(Root,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(DirectoryPath);}}
  internal void Image(string name,Bitmap bitmap){bitmap.Save(Path.Combine(DirectoryPath,name+".png"),ImageFormat.Png);}
  internal void Receipt(object value){FlowJson.Write(Path.Combine(DirectoryPath,"comparison.json"),value);}
  internal string[] Files(){return Directory.GetFiles(DirectoryPath).OrderBy(p=>p).ToArray();}
  internal static void RetainForBenchmark(Dictionary<string,object> row,string trial){
   if(!row.ContainsKey("details"))return;var details=FlowJson.Obj(row["details"]);if(!details.ContainsKey("execution")||details["execution"]==null)return;var execution=FlowJson.Obj(details["execution"]);if(!execution.ContainsKey("local_revalidation")||execution["local_revalidation"]==null)return;var local=FlowJson.Obj(execution["local_revalidation"]);if(!local.ContainsKey("evidence_files"))return;
   string dir=Path.Combine(trial,"evidence");Directory.CreateDirectory(dir);
   foreach(object value in FlowJson.Array(local["evidence_files"])){string source=Path.GetFullPath((string)value);if(!source.StartsWith(Path.GetFullPath(Root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Comparison evidence outside local cache.");var info=new FileInfo(source);if(!info.Exists||(info.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Comparison evidence unavailable.");string dest=Path.Combine(dir,new DirectoryInfo(info.DirectoryName).Name+"-"+info.Name);if(File.Exists(dest))continue;if(Directory.GetFiles(dir).Sum(p=>new FileInfo(p).Length)+info.Length>134217728)throw new IOException("Trial evidence cap128MiB reached.");File.Copy(source,dest,false);}
  }
 }
}
