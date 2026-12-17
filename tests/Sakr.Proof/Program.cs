// Uso: Sakr.Proof <cópia de decisoes.jsonl> <analises.json da 5.0>
// Compara as respostas de Jack com a sugestão que ele viu e com a da versão anterior. A conta foi escrita antes de abrir as decisões.
// Use sempre uma cópia: o caderno de decisões abre para gravação.
using System.Text.Json;using Sakr.Classification;using Sakr.Project;using Sakr.Review;
string[] proof=["vtawwardrobe9.esp","[fb] modern triggermen.esp","minutemen operator armor mashup.esp","vtawnellcombatsuit.esp","vtawnellcombatsuit.esl"];
using var j=new ReviewJournal(args[0]);
var old=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(File.ReadAllBytes(args[1]))!.GroupBy(p=>p.Key.Split('|')[^1]).ToDictionary(g=>g.Key,g=>g.First().Value.GetProperty("Suggestions").EnumerateArray().Select(s=>s.GetProperty("Keyword").GetString()!).ToHashSet());
var all=j.Current.Where(d=>proof.Contains(d.Garment.Split('|')[0])).ToArray();
Console.WriteLine($"linhas ilegiveis {j.Unreadable}; decisoes da prova {all.Length}: "+string.Join(", ",all.GroupBy(d=>d.Status).Select(g=>$"{g.Key} {g.Count()}")));
foreach(var g in all.GroupBy(d=>d.Garment.Split('|')[0]))Console.WriteLine($"  {g.Key}: {g.Count()}");
var rows=all.Where(d=>d.Status==ReviewStatus.Approved).Select(d=>{string f=GarmentFingerprint.Exact(d.Fingerprint);return new Row(d.Garment,[..d.Choice.Names],[..d.Suggested],old.GetValueOrDefault(f)??old.GetValueOrDefault(f.Replace("c1:","")));}).ToArray();
Console.WriteLine($"aprovadas {rows.Length}; com a sugestao 5.0 guardada {rows.Count(r=>r.Old!=null)}");
var both=rows.Where(r=>r.Old!=null).ToArray();
foreach(var (name,set) in new[]{("todas",both),("so com alguma keyword (Jack, 5.0 ou 5.1)",both.Where(r=>r.Gold.Count+r.New.Count+r.Old!.Count>0).ToArray()),("Vtaw",both.Where(r=>r.Key.StartsWith("vtaw")).ToArray()),("autores novos",both.Where(r=>!r.Key.StartsWith("vtaw")).ToArray())}){
 Console.WriteLine($"== {name}: {set.Length} pecas");P("5.0",set,r=>r.Old!);P("5.1",set,r=>r.New);}
Console.WriteLine("== keywords da 5.1 (TP FP FN) e 5.0");
foreach(var k in SakrCatalog.All.Select(k=>k.Name)){var a=C(both,r=>r.New,k);var b=C(both,r=>r.Old!,k);if(a.Item1+a.Item2+a.Item3+b.Item2>0)Console.WriteLine($"{k,-22} {a.Item1,4}{a.Item2,4}{a.Item3,4}   {b.Item1,4}{b.Item2,4}{b.Item3,4}");}
(int,int,int) C(Row[] s,Func<Row,HashSet<string>> got,string? only=null){int tp=0,fp=0,fn=0;foreach(var r in s){var w=r.Gold.Where(k=>only==null||k==only).ToHashSet();var h=got(r).Where(k=>only==null||k==only).ToHashSet();tp+=h.Count(w.Contains);fp+=h.Count(k=>!w.Contains(k));fn+=w.Count(k=>!h.Contains(k));}return(tp,fp,fn);}
void P(string n,Row[] s,Func<Row,HashSet<string>> got){if(s.Length==0)return;var(tp,fp,fn)=C(s,got);static bool B(string k)=>SakrCatalog.Named(k).IsBase;
 int ex=s.Count(r=>got(r).SetEquals(r.Gold)),ba=s.Count(r=>got(r).Where(B).ToHashSet().SetEquals(r.Gold.Where(B)));
 double e=s.Average(r=>{var a=SakrRating.Of(r.Gold);var b=SakrRating.Of(got(r));return(Math.Abs(a.Upper-b.Upper)+Math.Abs(a.Lower-b.Lower))/2.0;});
 Console.WriteLine($"  {n}: precisao {100.0*tp/Math.Max(1,tp+fp):0.0} recall {100.0*tp/Math.Max(1,tp+fn):0.0} F1 {200.0*tp/Math.Max(1,2*tp+fp+fn):0.0} | exatas {ex}/{s.Length} ({100.0*ex/s.Length:0}%) | bases {ba} ({100.0*ba/s.Length:0}%) | erro de nota {e:0.0}");}
record Row(string Key,HashSet<string> Gold,HashSet<string> New,HashSet<string>? Old);
