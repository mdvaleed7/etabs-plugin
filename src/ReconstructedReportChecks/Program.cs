using System.Data;
using CSiNET8PluginExample1;
int n=0;void Need(bool ok,string label){if(!ok)throw new Exception(label);n++;}
DataTable Table(string name,string value){var t=new DataTable(name);t.Columns.Add("Metric");t.Rows.Add(value);return t;}
var result=Table("Result<&>","42");var basis=Table("Basis","Input<&>");
var at=DateTimeOffset.UnixEpoch;
var capture=ReportCapture.Take(result,basis,at);
Need(capture.Basis!=null&&capture.Result.At==capture.Basis.At,"One timestamp pair");
string digest=capture.Digest;
result.Rows[0][0]="mutated";basis.Rows[0][0]="mutated input";
Need(capture.Result.Rows[1][0]=="42"&&capture.Basis!.Rows[1][0]=="Input<&>"&&capture.Digest==digest,"Deep immutable captured values");
var leaked=capture.Result;leaked.Rows[1][0]="altered";
Need(capture.Result.Rows[1][0]=="42","Getter defensive copy");
var later=ReportCapture.Take(Table("Later","99"),null,at.AddMinutes(2));
string html=HtmlReportGenerator.Build(at,null,null,null,[],"Report",captures:[later,capture]);
Need(html.Contains("id=\"item2\"")&&!html.Contains("id=\"item3\"")&&html.IndexOf("99</td>",StringComparison.Ordinal)<html.IndexOf("42</td>",StringComparison.Ordinal),"Pair is one ordered report item");
Need(html.Contains("Input&lt;&amp;&gt;")&&html.Contains("Calculation inputs / basis")&&html.Contains(digest)&&html.Contains("SOURCE NOT VERIFIED")&&!html.Contains("mutated input"),"Escaping, immutable basis, pair hash and source qualification");
Need(html.Contains("Calculation basis NOT SUPPLIED"),"Result-only explicitly held");
string removed=HtmlReportGenerator.Build(at,null,null,null,[],"Report",captures:[later]);
Need(!removed.Contains("Input&lt;&amp;&gt;")&&!removed.Contains("42</td>"),"Remove pair as one record");
using var sw=new StringWriter();ScheduleExport.WriteStandaloneReport(sw,Table("Standalone","4"),Table("Inputs","5"),true);
Need(sw.ToString().Contains("Bound result/basis SHA256")&&sw.ToString().Contains("Inputs")&&sw.ToString().Contains("NOT FOR CONSTRUCTION"),"Standalone same capture writer");
try{ReportCapture.Take(Table("OK","1"),new DataTable(),at);throw new Exception("Missing basis accepted");}catch(InvalidOperationException){n++;}
Console.WriteLine($"PASS {n} new reconstructed result/basis capture checks.");
using var tiny=new MemoryStream();
byte[] png=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGP4z8AAAAMBAQDJ/pLvAAAAAElFTkSuQmCC");
var drawing=ReportDrawing.Take(png,png,"Section<&>","Drawing R<&>1","one.png",capture,true,at);
Need(ReportDrawing.ProbeOriginal(png)==(1,1),"Original PNG dimensions preflight");
Need(drawing.Width==1&&drawing.Height==1&&drawing.Association==capture.Digest,"Actual PNG structural check and captured association");
string pHash=drawing.PngDigest;var bytes=drawing.Bytes();bytes[0]=0;
Need(drawing.Bytes()[0]==137&&drawing.PngDigest==pHash,"Frozen bytes and checksum");
var numeric=new DataTable("Display");numeric.Columns.Add("Mark");numeric.Columns.Add("Value",typeof(double));
numeric.Rows.Add("001.000","1.2456");numeric.Rows.Add("002",0.00041);
var rounded=ReportCapture.Take(numeric,numeric,at);
var branded=HtmlReportGenerator.Build(at,null,null,null,[],"Trial",new("P","D","R","A","Company <one>",drawing,2,false),captures:[rounded]);
Need(branded.Contains("Company &lt;one&gt;")&&branded.Contains(drawing.DataUri)&&branded.Contains(">1.25<")&&branded.Contains(">1.2456<")&&branded.Contains(">001.000<"),"logo and presentation keep source and IDs");
Need(rounded.Result.Rows[1][1]=="1.2456"&&rounded.Result.Display(2,true)[2][1]=="0.00041","small nonzero and original remain exact");
string mixed=HtmlReportGenerator.Build(at,null,null,null,[],"Report",items:[later,drawing,capture]);
Need(mixed.Contains(drawing.DataUri)&&mixed.Contains("Section&lt;&amp;&gt;")&&mixed.Contains("Drawing R&lt;&amp;&gt;1")&&mixed.Contains(pHash)&&mixed.Contains(capture.Digest),"HTML embedded frozen raster, caption and association");
Need(mixed.IndexOf("Section&lt;&amp;&gt;",StringComparison.Ordinal)<mixed.IndexOf("42</td>",StringComparison.Ordinal),"Drawing order preserved");
string word=HtmlReportGenerator.Build(at,null,null,null,[],"Report",items:[capture,drawing],wordCompatible:true);
Need(word.Contains(drawing.Marker)&&!word.Contains("data:image"),"Word marker path uses exact associated raster, not unsupported data URI");
Need(!ReportDrawing.MayRemove([capture,drawing],capture)&&ReportDrawing.MayRemove([capture,drawing],drawing),"Association remove guard");
try{HtmlReportGenerator.Build(at,null,null,null,[],"Report",items:[drawing]);throw new Exception("Orphan drawing accepted");}catch(InvalidDataException){n++;}
try{ReportDrawing.Take(png,png,"Caption","R","a.png",capture,false,at);throw new Exception("Unreviewed drawing accepted");}catch(InvalidDataException){n++;}
try{ReportDrawing.Take(png,bytes,"Caption","R","a.png",null,true,at);throw new Exception("Corrupt PNG accepted");}catch(InvalidDataException){n++;}
var standalone=ReportDrawing.Take(png,png,"Only","R","a.png",null,true,at);
Need(HtmlReportGenerator.Build(at,null,null,null,[],"Report",items:[standalone]).Contains(standalone.DataUri),"Drawing-only report usable");
Console.WriteLine($"PASS {n} total reconstructed report checks.");
SlabPackageChecks.Run();
CantileverPackageChecks.Run();
FlatSlabPackageChecks.Run();
OpeningPackageChecks.Run();
