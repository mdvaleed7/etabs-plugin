using System.Data;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using CSiNET8PluginExample1;
using static CSiNET8PluginExample1.GroupedConfinementReview;
internal static class GroupedConfinementChecks
{
    internal static void Run()
    {
        int n=0;
        void Need(bool ok,string what){if(!ok)throw new Exception(what);n++;}
        void Reject(System.Action action){try{action();throw new Exception("Expected group hold.");}catch(InvalidDataException){n++;}}
        Member M(string mark,double width=500,string material="M30 / Fe500",string axes="Reviewed local 2/3",int offset=0)
        {
            var geo=new MixedPerimeterReview.Geometry(mark,"Column",width,500,3,3,0,40,10,3000,600,100,150,false);
            int[] dia=Enumerable.Range(0,8).Select(i=>(i+offset)%2==0?20:16).ToArray();
            var c=MixedPerimeterReview.Positions(geo,dia);var missing=new MixedPerimeterReview.Cut(null,"");var cuts=Enumerable.Repeat(missing,dia.Length).ToArray();cuts[0]=new(3100,"Review "+mark);
            return new(mark,"L1",material,axes,"Drawing "+mark,MixedPerimeterReview.Build(geo,dia,new("Review "+mark,25,40,50,50,7850,cuts,missing,Enumerable.Repeat(missing,c.Ties).ToArray(),true)));
        }
        Member[] m=[M("C1"),M("C2"),M("C3",550),M("C4",material:"M35 / Fe500"),M("C5",axes:"Other axes"),M("C6",offset:1)];
        Need(Signature(m[0])==Signature(m[1])&&m.Skip(2).All(v=>Signature(v)!=Signature(m[0])),"Exact geometry, material, axes and bar roster compatibility");
        var shared=Propagate(m,"C1",["C6"]);
        Need(Signature(shared[5])==Signature(m[0])&&shared[5].Cage.Geometry.Mark=="C6"&&shared[5].Cage.Inputs.MainCuts.All(c=>c.Length==null),"Shared bars, independent member, cuts cleared");
        Reject(()=>Propagate(m,"C1",["C6","C4"]));
        Reject(()=>Propagate(m,"C1",["C3"]));
        Need(Signature(m[5])!=Signature(shared[5]),"Original roster unchanged");
        var saved=JsonSerializer.Deserialize<SavedMember>(JsonSerializer.Serialize(SavedMember.From(m[0])))!;
        Need(Signature(saved.Restore())==Signature(m[0]),"Rebuild from project inputs");
        Key[] keys=[new("Case1","Single","I"),new("Case2","Single","J")];
        GroupedConfinementReview.Action[] actions=m.SelectMany((v,i)=>keys.Select((k,j)=>new GroupedConfinementReview.Action(v.Id,k,i<2&&j==0?-200:100+i+j,10+i,20+j,5,-30+i+j,50+10*i+j,"Source "+v.Id+" "+k.Case))).ToArray();
        var r=Build(m,keys,actions,"Independent actual model and reviewed demand basis",true);
        Need(r.Groups.Length==5&&r.Groups[0].Members.Select(x=>x.Id).SequenceEqual(new[]{"C1","C2"}),"Grouping never combines differing sections");
        Need(r.Register.Rows.Count==6&&r.Actions.Rows.Count==12,"Every member and raw action preserved");
        var min=r.Envelope.AsEnumerable().Where(x=>x["Group"].Equals("G001")&&x["Component"].Equals("P")&&x["Sense"].Equals("Min")).ToArray();
        Need(min.Length==2&&min.All(x=>Convert.ToDouble(x["Signed value"])==-200),"All actual tied compression extrema kept");
        Need(min.Select(x=>Convert.ToDouble(x["V2 kN"])).SequenceEqual(new[]{10d,11d})&&min.All(x=>x["Case"].Equals("Case1")&&x["Station"].Equals("I")),"Governing full original concurrent vector, not independently mixed");
        var max=r.Envelope.AsEnumerable().Single(x=>x["Group"].Equals("G001")&&x["Component"].Equals("M3")&&x["Sense"].Equals("Max"));
        Need(max["Governing member"].Equals("C2")&&max["Case"].Equals("Case2")&&Convert.ToDouble(max["Signed value"])==61&&Convert.ToDouble(max["P kN"])==102,"Independent positive moment and retained axial value");
        var sub=r.Quantities.AsEnumerable().Single(x=>x["Group"].Equals("G001")&&x["Member"].Equals("GROUP SUBTOTAL"));
        Need(Math.Abs(Convert.ToDouble(sub["Reviewed mass kg"])-2*3.1*7850*Math.PI*.020*.020/4)<1e-9&&sub["Review / source"].ToString()!.Contains("partial"),"Independent reviewed quantity and partial subtotal");
        Need(Build(m,[],[],"geometry-only",true).Envelope.AsEnumerable().All(x=>x["Source / review"].ToString()!.Contains("NOT CHECKED")),"No action inference in geometry-only");
        Reject(()=>Build(m,keys,actions.Skip(1).ToArray(),"Basis",true));Reject(()=>Build(m,keys,[..actions,actions[0]],"Basis",true));
        Reject(()=>Build(m,[keys[0],keys[0]],actions,"Basis",true));Reject(()=>Build(m,keys,[actions[0] with{Basis=""},..actions.Skip(1)],"Basis",true));
        Reject(()=>Build(m,keys,[actions[0] with{P=double.NaN},..actions.Skip(1)],"Basis",true));Reject(()=>Build([m[0],m[0]],[],[],"Basis",true));
        Reject(()=>Build(m,keys,actions,"Basis",false));Reject(()=>Build([m[0] with{Id="Different"}],[],[],"Basis",true));
        int previous=n;
        var oldSig=Signature(m[0]);var target=new[]{"C1","C2"};var proposed=m[0].Cage.Geometry with{EndPitch=80,MidPitch=120};
        int[] changed=[20,20,16,20,20,16,20,20];
        var missingCut=new MixedPerimeterReview.Cut(null,"");var proposedCage=MixedPerimeterReview.Positions(proposed,changed);
        var settings=new MixedPerimeterReview.Settings("Option R2",25,40,50,50,7850,Enumerable.Repeat(missingCut,changed.Length).ToArray(),missingCut,Enumerable.Repeat(missingCut,proposedCage.Ties).ToArray(),true);
        var updated=ApplyCommonCage(m,target,oldSig,proposed,changed,settings,"Option R2",true);
        Need(updated[0].Cage.Points.Select(p=>p.D).SequenceEqual(changed)&&updated[1].Cage.Points.Select(p=>p.D).SequenceEqual(changed),"Explicit same-cage graphical bar option applied to both members");
        Need(updated.Take(2).All(x=>x.Cage.EndSpacing<=80&&x.Cage.MidSpacing<=120&&x.Cage.Geometry.Height==3000),"Reviewed option pitches applied without changing member dimensions");
        Need(updated.Select(x=>(x.Id,x.Source,x.Story,x.Material,x.Axes)).SequenceEqual(m.Select(x=>(x.Id,x.Source,x.Story,x.Material,x.Axes))),"Original member identities, local axes, materials and sources retained");
        Need(updated.Skip(2).Zip(m.Skip(2)).All(x=>ReferenceEquals(x.First,x.Second))&&m[0].Cage.Geometry.EndPitch==100,"Atomic copy; unrelated members and original source unchanged");
        Need(updated.Take(2).All(x=>x.Cage.Schedule.AsEnumerable().All(y=>y.IsNull("Reviewed cut each mm"))&&x.Cage.Basis.AsEnumerable().Any(y=>y[0].Equals("Prior exact cage signature")&&y[1].Equals(oldSig))),"No stale cut lengths carried; provenance of common revision retained");
        var rr=Build(updated,keys,actions,"Review option against unchanged member actions",true);
        Need(rr.Actions.AsEnumerable().Select(x=>string.Join("|",x.ItemArray)).SequenceEqual(r.Actions.AsEnumerable().Select(x=>string.Join("|",x.ItemArray))),"All exact member action vectors unchanged");
        Need(rr.Envelope.AsEnumerable().Select(x=>string.Join("|",x.ItemArray)).SequenceEqual(r.Envelope.AsEnumerable().Select(x=>string.Join("|",x.ItemArray))),"Original governing action evidence unchanged");
        Need(rr.Groups[0].Signature!=oldSig&&rr.Groups[0].Members.Length==2&&rr.Quantities.AsEnumerable().Single(x=>x["Group"].Equals("G001")&&x["Member"].Equals("GROUP SUBTOTAL")).IsNull("Reviewed mass kg"),"New exact group drawing and quantity scope, no stale total");
        Reject(()=>ApplyCommonCage(m,["C1","C3"],oldSig,proposed,changed,settings,"Option",true));
        Reject(()=>ApplyCommonCage(updated,target,oldSig,proposed,changed,settings,"Stale option",true));
        Reject(()=>ApplyCommonCage(m,target,oldSig,proposed with{Width=600},changed,settings,"Option",true));
        Reject(()=>ApplyCommonCage(m,target,oldSig,proposed,changed,settings with{HoopCut=new(1800,"Other member cut")},"Option",true));
        Reject(()=>ApplyCommonCage(m,target,oldSig,proposed,changed,settings with{MinClear=500},"Option",true));
        Reject(()=>ApplyCommonCage(m,target,oldSig,proposed,changed,settings,"Option",false));
        using(var optionBytes=new MemoryStream()){Package(optionBytes,rr);optionBytes.Position=0;using var optionZip=new ZipArchive(optionBytes,ZipArchiveMode.Read,true);using var sr=new StreamReader(optionZip.GetEntry("index.html")!.Open());Need(sr.ReadToEnd().Contains("Option R2")&&optionZip.GetEntry("G001-section-elevation.dxf")!=null,"Revised shared option appears in actual exported report/drawing");}
        Console.WriteLine($"PASS {n-previous} new common cage option/propagation checks.");
        int optionOld=n;
        // Independent alternate width/depth ties, common geometry, no transferred individual cuts.
        var aSettings=settings with{TieMode="AlongWidth",CrossTieDia=8,TieCuts=[missingCut]};
        var bSettings=settings with{TieMode="All",CrossTieDia=10,TieCuts=[missingCut,missingCut]};
        var alternatives=new[]{new GroupCageOptions.Option("Width ties",proposed,changed,aSettings),new GroupCageOptions.Option("Both directions",proposed,changed,bSettings)};
        var comparison=GroupCageOptions.Build(m,r.Groups[0],alternatives,r.Actions);
        Need(comparison.Summary.Rows.Count==3&&comparison.Options.Length==2&&comparison.Summary.Rows[0]["Option"].Equals("BASELINE"),"Two independent alternatives and unchanged baseline side by side");
        var oA=comparison.Options[0].Updated[0].Cage;var oB=comparison.Options[1].Updated[0].Cage;
        Need(oA.Ties.Length==1&&oA.CrossTieDia==8&&oA.TieMode=="AlongWidth"&&oB.Ties.Length==2&&oB.CrossTieDia==10,"Actual independently selected tie topology and diameter");
        Need(oA.Schedule.AsEnumerable().Single(r=>r["Role"].Equals("Cross tie schematic"))["Diameter mm"].Equals(8),"Actual tie quantity register uses separate selected diameter");
        var rowA=comparison.Summary.Rows[1];var rowB=comparison.Summary.Rows[2];
        Need(Convert.ToInt32(rowA["Total schematic ties"])==2*oA.Levels.Length&&Convert.ToInt32(rowB["Total schematic ties"])==4*oB.Levels.Length,"Independent two-member tie and hoop quantities");
        Need(Math.Abs(Convert.ToDouble(rowA["Nominal tie centreline m"])-2*oA.Levels.Length*double.Hypot(oA.Points[oA.Ties[0].A].X-oA.Points[oA.Ties[0].B].X,oA.Points[oA.Ties[0].A].Y-oA.Points[oA.Ties[0].B].Y)/1000)<1e-9,"Actual schematic tie nominal length, no invented hooks");
        Need(Signature(comparison.Options[0].Updated[0])!=Signature(comparison.Options[1].Updated[0])&&Signature(m[0])==oldSig,"Tie topology/diameter differentiates exact reviewed signature and baseline unchanged");
        Need(comparison.Basis.AsEnumerable().Count(x=>x[0].Equals("Original concurrent action (unchanged)"))==4&&comparison.Html.Contains("Width ties")&&comparison.Html.Contains("AlongWidth T8"),"Original member actions and actual alternative drawings in all-option report");
        Need(comparison.Options.All(o=>o.Updated.Take(2).All(x=>x.Cage.Schedule.AsEnumerable().All(y=>y.IsNull("Reviewed cut each mm")))),"No cut mass/fabrication evidence copied");
        Reject(()=>GroupCageOptions.Build(m,r.Groups[0],[alternatives[0],alternatives[0]],r.Actions));
        Reject(()=>GroupCageOptions.Build(m,r.Groups[0],[alternatives[0] with{Settings=aSettings with{CrossTieDia=12}}],r.Actions));
        Reject(()=>GroupCageOptions.Build(m,r.Groups[0],[alternatives[0] with{Settings=aSettings with{TieCuts=[]}}],r.Actions));
        Reject(()=>GroupCageOptions.Build(m,r.Groups[0],[alternatives[0] with{Settings=aSettings with{TieMode="Unsupported"}}],r.Actions));
        Need(comparison.Options[0].Updated.Skip(2).Zip(m.Skip(2)).All(x=>ReferenceEquals(x.First,x.Second)),"Options don't change unrelated members");
        Console.WriteLine($"PASS {n-optionOld} new independent hoop/tie/common cage comparison checks.");
        var bytes=new MemoryStream();Package(bytes,r);bytes.Position=0;
        using var zip=new ZipArchive(bytes,ZipArchiveMode.Read,true);
        string Read(string name){using var e=zip.GetEntry(name)!.Open();using var sr=new StreamReader(e);return sr.ReadToEnd();}
        Need(zip.Entries.Count==27&&zip.GetEntry("G001/member-02.dxf")!=null&&Read("G001-section-elevation.dxf").Contains("$INSUNITS\n70\n4")&&Read("index.html").Contains("C1, C2"),"One representative actual drawing per exact group plus reports");
        using var manifest=JsonDocument.Parse(Read("manifest.json"));
        Need(manifest.RootElement.GetProperty("Groups").GetArrayLength()==5&&manifest.RootElement.GetProperty("Files").EnumerateArray().All(x=>{using var s=zip.GetEntry(x.GetProperty("Name").GetString()!)!.Open();return Convert.ToHexString(SHA256.HashData(s))==x.GetProperty("Sha256").GetString();}),"Every exported file hash and exact group membership");
        using var wb=new MemoryStream();using(var e=zip.GetEntry("signed-envelope.xlsx")!.Open())e.CopyTo(wb);wb.Position=0;using var book=new ZipArchive(wb,ZipArchiveMode.Read);
        Need(book.GetEntry("xl/worksheets/sheet2.xml")!=null&&book.GetEntry("xl/worksheets/sheet1.xml")!=null,"Actual paired Excel envelope and original basis sheets");
        if(Environment.GetEnvironmentVariable("HELPER_GROUP_WITNESS") is {Length:>0} path)File.WriteAllBytes(path,bytes.ToArray());
        Console.WriteLine($"PASS {n} fresh grouped confinement checks.");
    }
}
