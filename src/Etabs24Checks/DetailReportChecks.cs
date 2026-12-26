using System.Data;
using CSiNET8PluginExample1;
internal static class DetailReportChecks
{
    static void Check(bool pass,string why){if(!pass)throw new Exception(why);}
    static void Reject(Action a){try{a();}catch(InvalidOperationException){return;}throw new Exception("Expected refusal");}
    internal static int Run()
    {
        var at=DateTimeOffset.Parse("2026-12-23T00:00:00Z");
        var a=new ReportSource(@"C:\QA\A\same.EDB","24","kN_m_C",true,new string('A',64));
        var b=a with{Path=@"C:\QA\B\same.EDB"};
        var t=new DataTable("Force <A>"); t.Columns.Add("Case");t.Rows.Add("ULS & <script>");
        Check(ReportSource.Describe(t).Contains("SOURCE NOT VERIFIED"),"legacy source unknown");
        Reject(()=>ReportSource.Stamp(t,a,b,at,"case/step"));
        ReportSource.Stamp(t,a,a,at,"QA ULS / step1");
        var r=ReportSection.Capture(t,at,ReportSource.Describe(t));
        var hash=r.Digest; t.Rows[0][0]="changed"; ReportSource.Stamp(t,b,b,at,"different");
        Check(r.Context.Contains(a.Path)&&!r.Context.Contains(b.Path)&&r.Digest==hash&&r.Rows[1][0]=="ULS & <script>","snapshot is historical and immutable");
        var h=HtmlReportGenerator.Build(at,null,null,null,Array.Empty<DataTable>(),"QA",sections:new[]{r});
        Check(h.Contains("NOT FOR CONSTRUCTION")&&h.Contains(hash)&&h.Contains("&lt;script&gt;")&&!h.Contains("<script>"),"HTML provenance & escaping");
        // All three HTML-backed standalone formats use this exact writer.
        var basis=new DataTable("Inputs <basis>"); basis.Columns.Add("Input"); basis.Rows.Add("Fy = 500 MPa & <script>");
        ReportSource.Stamp(basis,a,a,at,"QA steel-grade basis");
        Reject(()=>ReportSection.CaptureBundle(t,basis,at));
        ReportSource.Stamp(basis,b,b,at,"QA steel-grade basis");
        var bundle=ReportSection.CaptureBundle(t,basis,at);
        Check(bundle.Inputs!=null&&bundle.BundleDigest!=r.BundleDigest,"input belongs to the captured result");
        var imagePath=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".png");
        var imageFiles=new List<string>();
        try
        {
            using(var image=new Bitmap(2,2))image.Save(imagePath,System.Drawing.Imaging.ImageFormat.Png);
            var original=File.ReadAllBytes(imagePath);
            var drawing=ReportDrawing.Take(original,original,"QA drawing","synthetic fixture",imagePath,null,true,at);
            var illustrated=bundle with{Drawings=new[]{drawing}};
            Check(illustrated.BundleDigest!=bundle.BundleDigest,"drawing changes bundle digest");
            var drawingHtml=HtmlReportGenerator.Build(at,null,null,null,[],"QA",sections:new[]{illustrated});
            Check(drawingHtml.Contains("data:image/png;base64,")&&drawingHtml.Contains(drawing.PngDigest),"drawing embedded in HTML");
            var wordHtml=WordReportExporter.LocalImages(drawingHtml,imagePath,imageFiles);
            Check(imageFiles.Count==1&&File.Exists(imageFiles[0])&&!wordHtml.Contains("data:image/png;base64,"),"Word local image materialization");
        }
        finally{File.Delete(imagePath);foreach(var file in imageFiles)File.Delete(file);}
        var resultHash=ReportSection.Capture(t,at,ReportSource.Describe(t)).Digest;
        var basisHash=ReportSection.Capture(basis,at,ReportSource.Describe(basis)).Digest;
        foreach(bool browser in new[]{false,true})
        {
            using var output=new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
            ScheduleExport.WriteStandaloneReport(output,t,basis,browser);
            var html=output.ToString();
            Check(html.Contains("Force &lt;A&gt;")&&html.Contains("Inputs &lt;basis&gt;")&&
                html.Contains("Fy = 500 MPa &amp; &lt;script&gt;")&&!html.Contains("<script>"),"standalone results and input basis escaping");
            Check(html.Contains(resultHash)&&html.Contains(basisHash)&&html.Contains(b.Path)&&
                html.Contains("QA steel-grade basis")&&html.Contains("different")&&html.Contains("NOT FOR CONSTRUCTION")&&html.Contains("(UTC)"),
                "standalone separate digests, independent provenance and review scope");
            Check(html.Contains("window.print()")==browser,"browser print control remains specific to HTML");
        }
        using(var output=new StringWriter())
        {
            var unverified=basis.Clone(); unverified.ExtendedProperties.Clear(); unverified.Rows.Add("unknown basis");
            ScheduleExport.WriteStandaloneReport(output,t,unverified,false);
            Check(output.ToString().Contains("SOURCE NOT VERIFIED"),"unverified input basis visibly identified");
        }
        using(var output=new StringWriter())
        {
            Reject(()=>ScheduleExport.WriteStandaloneReport(output,t,basis.Clone(),false));
            Check(output.ToString().Length==0,"empty supplied input basis refused before output");
        }
        using(var output=new StringWriter())
        {
            ScheduleExport.WriteStandaloneReport(output,t,null,false);
            Check(output.ToString().Contains(resultHash)&&!output.ToString().Contains(basisHash),"result-only schedule remains supported");
        }
        // Offscreen controls only; deliberately no CSI host, and never show the form.
        using(var plan=new BeamPlanForm(null!))
        {
            T Field<T>(string name) => (T)typeof(BeamPlanForm).GetField(name,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(plan)!;
            var list=Field<ListBox>("_list"); var grid=Field<DataGridView>("_results"); var status=Field<Label>("_status");
            var tolerance=Field<NumericUpDown>("_lineTolerance"); var vertical=Field<ComboBox>("_verticalOrder");
            Check(tolerance.Value==300&&vertical.SelectedIndex==0,"beam numbering defaults");
            list.Items.Add("old draft mark");grid.Rows.Add("old result"); tolerance.Value=100;
            Check(list.Items.Count==0&&grid.Rows.Count==0&&status.Text.Contains("Scan beams again"),"changed tolerance invalidates old numbered results");
            list.Items.Add("old draft mark");grid.Rows.Add("old result"); vertical.SelectedIndex=1;
            Check(list.Items.Count==0&&grid.Rows.Count==0&&status.Text.Contains("Scan beams again"),"changed Y ordering invalidates old numbered results");
        }
        var m=new FrameReleaseMember{Name="F1",Label="B1",Story="L1",Section="B",IPoint="I",JPoint="J",LocalAxesDegrees=0};
        bool[] i=[false,false,false,false,false,true],j=new bool[6];
        var (pi,pj)=ReleasePreview.Build(m,i,j,ReleaseEdit.Add);
        Check(pi[5]&&!pj[5]&&!m.IEnd[5],"release preview no mutation");
        ReleasePreview.ValidateAssignment(pi,pj);
        Reject(()=>ReleasePreview.ValidateAssignment(new[]{true,false,false,false,false,false},new[]{true,false,false,false,false,false}));
        Reject(()=>ReleasePreview.ValidateAssignment(new[]{false,false,true,false,true,false},new[]{false,false,false,false,true,false}));
        Reject(()=>ReleasePreview.ValidateAssignment(new[]{false,true,false,false,false,true},new[]{false,false,false,false,false,true}));
        m.JEnd[5]=true; m.IEnd[0]=true;
        var (si,sj)=ReleasePreview.BuildSecondary(m,true,false,false,true,ReleaseEdit.Add);
        Check(si[5]&&si[0]&&sj[5]&&!m.IEnd[5],"I-only selected moment, preserve opposite and translations");
        var (ri,rj)=ReleasePreview.BuildSecondary(m,false,true,true,false,ReleaseEdit.Replace);
        Check(ri[0]&&rj[4]&&!rj[5]&&!ri[4],"J-only replace local moment flags without touching other end");
        var (ci,cj)=ReleasePreview.BuildSecondary(m,true,false,false,false,ReleaseEdit.Clear);
        Check(ci[0]&&cj[5],"Clear only candidate end moments; preserve other end and DOFs");
        Reject(()=>ReleasePreview.BuildSecondary(m,false,false,true,false,ReleaseEdit.Add));
        Reject(()=>ReleasePreview.BuildSecondary(m,true,false,false,false,ReleaseEdit.Add));
        Reject(()=>ReleasePreview.BuildSecondary(new FrameReleaseMember{IPoint="I",JPoint="J",Section="B",AdvancedAxes=true,LocalAxesDegrees=0},true,false,true,false,ReleaseEdit.Add));
        m.IValues[5]=123; Reject(()=>ReleasePreview.Build(m,i,j,ReleaseEdit.Add));
        var moved=new FrameReleaseMember{Name="F1",Label="B1",Story="L2",Section="B",IPoint="I",JPoint="J",LocalAxesDegrees=0};
        Check(!ReleasePreview.Same(m,moved),"exact story and spring state");
        var (span,height)=DrawingExtent.Measure(new[]{(5000d,300d,500d),(6000d,600d,800d)},.55);
        Check(Math.Abs(span-11330)<1e-9&&Math.Abs(height-1130)<1e-9,"multi-span mixed cage extents");
        foreach(bool round in new[]{false,true})
        {
            var member=new ColumnScheduleForm.Member{Kind=round ? ColumnScheduleForm.MemberType.CircularColumn:ColumnScheduleForm.MemberType.Column,
                Width=400,Depth=500,Main=20,Cover=40,ToMain=true,Across=3,Down=4,RoundCount=8};
            using var writer=new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
            ColumnScheduleForm.WriteCage(writer,member);
            var lines=writer.ToString().Split('\n').Select(l=>l.TrimEnd('\r')).ToArray();
            var bars=new List<(double X,double Y,double R)>();
            bool circle=false,main=false; double x=0,y=0,radius=0;
            for(int k=0;k+1<lines.Length;k+=2)
            {
                int code=int.Parse(lines[k]);string val=lines[k+1];
                if(code==0){if(circle&&main)bars.Add((x,y,radius));circle=val=="CIRCLE";main=false;}
                if(!circle)continue;
                if(code==8)main=val=="MAIN";
                if(code is 10 or 20 or 40)
                {
                    double value=double.Parse(val,System.Globalization.CultureInfo.InvariantCulture);
                    if(code==10)x=value;else if(code==20)y=value;else radius=value;
                }
            }
            Check(bars.Count==(round?8:10)&&bars.All(p=>Math.Abs(p.R-10)<1e-9),"DXF bar count/diameters");
            Check(bars.All(p=>round? Math.Abs(Math.Sqrt(Math.Pow(p.X-200,2)+Math.Pow(p.Y-200,2))+p.R-160)<1e-7 :
                Math.Min(Math.Min(p.X,400-p.X),Math.Min(p.Y,500-p.Y))-p.R>=39.999999),"DXF section cover");
        }
        Console.WriteLine("PASS report source, snapshot, standalone HTML/DOCX/PDF shared-input provenance, offscreen beam-numbering invalidation, per-end release preview, drawing extent and column DXF guards (no Word or ETABS runtime)");
        return 0;
    }
}
