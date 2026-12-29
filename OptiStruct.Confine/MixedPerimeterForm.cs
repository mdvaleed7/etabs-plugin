using System.Globalization;
using System.Drawing.Drawing2D;
using static CSiNET8PluginExample1.MixedPerimeterReview;
namespace CSiNET8PluginExample1;
internal sealed class MixedPerimeterForm:Form
{
    private readonly Geometry geometry;private int[] diameters;
    private readonly PictureBox canvas=new(){Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly DataGridView main=Grid(),ties=Grid(),schedule=Grid(true);
    private readonly ComboBox chosen=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=70},tieMode=new(){DropDownStyle=ComboBoxStyle.DropDownList,Width=115};
    private readonly TextBox tieDia=new(){Width=65};
    private (int A,int B)[] tiePairs=[];
    private readonly TextBox source=new(){Width=300},min=new(){Width=70},endCover=new(){Width=70},first=new(){Width=70},last=new(){Width=70},density=new(){Width=70,Text="7850"},hoopCut=new(){Width=90},hoopEvidence=new(){Width=230};
    private readonly CheckBox reviewed=new(){Text="Reviewed geometry, min clear, end offsets and supplied cuts",AutoSize=true};
    private readonly Button export=new(){Text="Export HTML / SVG / DXF…",AutoSize=true,Enabled=false},qty=new(){Text="Export quantities + basis…",AutoSize=true,Enabled=false},use=new(){Text="Use diameters in legacy schedule",AutoSize=true,Enabled=false};
    private readonly Label status=new(){Dock=DockStyle.Bottom,Height=50,ForeColor=Color.Maroon};
    private readonly TabControl tabs=new(){Dock=DockStyle.Fill};
    private DetailEngine.Cage? cage;private Result? result;private bool filling;
    public int[]? AcceptedDiameters {get;private set;}
    internal Result? AcceptedResult {get;private set;}
    internal Settings? AcceptedSettings {get;private set;}
    private Settings? builtSettings;
    internal MixedPerimeterForm(Geometry geometry,int[] bars,string sourceBasis,string? acceptLabel=null,Settings? saved=null)
    {
        this.geometry=geometry;diameters=bars.ToArray();if(acceptLabel!=null)use.Text=acceptLabel;source.Text=sourceBasis;Text="Reviewed mixed perimeter cage — column / wall boundary";
        Size=new(1320,780);MinimumSize=new(880,580);StartPosition=FormStartPosition.CenterParent;
        void Columns(DataGridView grid,params string[] headers){foreach(string h in headers){int i=grid.Columns.Add(h,h);grid.Columns[i].SortMode=DataGridViewColumnSortMode.NotSortable;}}
        Columns(main,"Bar","Diameter","X mm","Y mm","Reviewed cut mm (optional)","Cut basis");for(int i=0;i<4;i++)main.Columns[i].ReadOnly=true;
        Columns(ties,"Tie","From","To","Reviewed cut mm (optional)","Cut basis");for(int i=0;i<3;i++)ties.Columns[i].ReadOnly=true;
        main.SelectionMode=DataGridViewSelectionMode.FullRowSelect;main.MultiSelect=true;
        var split=new SplitContainer{Dock=DockStyle.Fill,Orientation=Orientation.Vertical,SplitterDistance=530};split.Panel1.Controls.Add(canvas);split.Panel2.Controls.Add(main);
        tabs.TabPages.Add(new TabPage("1 Select bars / section"){Controls={split}});tabs.TabPages.Add(new TabPage("2 Reviewed tie cuts"){Controls={ties}});tabs.TabPages.Add(new TabPage("3 Quantities"){Controls={schedule}});
        var bar=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(8)};
        void Field(string text,Control input){bar.Controls.Add(new Label{Text=text,AutoSize=true});bar.Controls.Add(input);input.TextChanged+=(_,_)=>Dirty();}
        Field("Source revision / basis",source);Field("Reviewed minimum clear mm",min);Field("End cover mm",endCover);Field("First centre offset mm",first);Field("Last centre offset mm",last);Field("Density kg/m³",density);
        bar.SetFlowBreak(density,true);
        chosen.Items.AddRange(new object[]{8,10,12,16,20,25,32});chosen.SelectedItem=20;bar.Controls.Add(new Label{Text="New dia",AutoSize=true});bar.Controls.Add(chosen);
        Button assign=new Button{Text="Apply diameter to selected bars",AutoSize=true},all=new Button{Text="Select all bars",AutoSize=true};bar.Controls.AddRange([assign,all]);
        tieMode.Items.AddRange(geometry.Kind=="CircularColumn"?new object[]{"All","None"}:new object[]{"All","AlongWidth","AlongDepth","None"});tieMode.SelectedIndex=0;tieDia.Text=geometry.Hoop.ToString(CultureInfo.CurrentCulture);bar.Controls.Add(new Label{Text="Schematic tie mode",AutoSize=true});bar.Controls.Add(tieMode);Field("Cross-tie dia mm",tieDia);
        tieMode.SelectedIndexChanged+=(_,_)=>{Dirty();Preview(true);};
        tieDia.TextChanged+=(_,_)=>{foreach(DataGridViewRow t in ties.Rows){t.Cells[3].Value="";t.Cells[4].Value="";}Dirty();};
        Field("Outer hoop cut mm (optional)",hoopCut);Field("Hoop cut basis",hoopEvidence);
        bar.SetFlowBreak(hoopEvidence,true);
        var build=new Button{Text="Build reviewed geometry",AutoSize=true};bar.Controls.AddRange([reviewed,build,export,qty,use]);
        assign.Click+=(_,_)=>{try{var rows=main.SelectedRows.Cast<DataGridViewRow>().Select(r=>r.Index).ToArray();if(rows.Length==0||chosen.SelectedItem is not int value)throw new InvalidDataException("Select bars on drawing or grid and a new diameter.");foreach(int i in rows){diameters[i]=value;main.Rows[i].Cells[4].Value="";main.Rows[i].Cells[5].Value="";}hoopCut.Clear();hoopEvidence.Clear();Dirty();Preview(true);}catch(Exception ex){status.Text=ex.Message;}};
        all.Click+=(_,_)=>main.SelectAll();
        canvas.MouseClick+=(_,e)=>{if(cage==null)return;var p=cage.Points.Select((v,i)=>(Index:i,Distance:double.Hypot(Project(v.X,v.Y).X-e.X,Project(v.X,v.Y).Y-e.Y))).MinBy(v=>v.Distance);if(p.Distance<=Math.Max(14,diameters[p.Index]*Scale()/2+5)){if((ModifierKeys&Keys.Control)==0)main.ClearSelection();main.Rows[p.Index].Selected=!main.Rows[p.Index].Selected;canvas.Invalidate();}};
        canvas.Paint+=(_,e)=>PaintSection(e.Graphics);canvas.Resize+=(_,_)=>canvas.Invalidate();main.SelectionChanged+=(_,_)=>canvas.Invalidate();
        main.CellValueChanged+=(_,_)=>{if(!filling)Dirty();};ties.CellValueChanged+=(_,_)=>{if(!filling)Dirty();};
        reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear();};
        build.Click+=(_,_)=>BuildReview();
        export.Click+=(_,_)=>SaveDrawing();qty.Click+=(_,_)=>{if(result!=null)ScheduleExport.Save(this,result.Schedule,result.Basis);};
        use.Click+=(_,_)=>{if(result!=null){AcceptedDiameters=diameters.ToArray();AcceptedResult=result;AcceptedSettings=builtSettings;DialogResult=DialogResult.OK;Close();}};
        Controls.AddRange([tabs,bar,status]);
        filling=true;foreach(int dia in diameters)main.Rows.Add(main.Rows.Count+1,dia);filling=false;
        if(saved!=null)
        {
            if(tieMode.Items.Contains(saved.TieMode))tieMode.SelectedItem=saved.TieMode;
            tieDia.Text=(saved.CrossTieDia??geometry.Hoop).ToString(CultureInfo.CurrentCulture);
        }
        Preview(true);
        if(saved!=null&&cage!=null)
        {
            min.Text=saved.MinClear.ToString("R");endCover.Text=saved.EndCover.ToString("R");
            first.Text=saved.FirstOffset.ToString("R");last.Text=saved.LastOffset.ToString("R");
            density.Text=saved.Density.ToString("R");hoopCut.Text=saved.HoopCut.Length?.ToString("R")??"";hoopEvidence.Text=saved.HoopCut.Evidence;
            void LoadCuts(DataGridView grid,Cut[] cuts,int col)
            {
                if(grid.Rows.Count!=cuts.Length)throw new InvalidDataException("Stored cut count changed.");
                for(int i=0;i<cuts.Length;i++)
                {
                    grid.Rows[i].Cells[col].Value=cuts[i].Length?.ToString("R");
                    grid.Rows[i].Cells[col+1].Value=cuts[i].Evidence;
                }
            }
            LoadCuts(main,saved.MainCuts,4);LoadCuts(ties,saved.TieCuts,3);
        }
    }
    private static DataGridView Grid(bool ro=false)=>new(){Dock=DockStyle.Fill,ReadOnly=ro,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
    private void Clear(){result=null;builtSettings=null;schedule.DataSource=null;export.Enabled=qty.Enabled=use.Enabled=false;}
    private void Dirty(){reviewed.Checked=false;Clear();}
    private void Preview(bool resetTies)
    {
        filling=true;try{
            for(int i=0;i<diameters.Length;i++)main.Rows[i].Cells[1].Value=diameters[i];
            cage=Positions(geometry,diameters);
            for(int i=0;i<cage.Points.Length;i++){main.Rows[i].Cells[2].Value=cage.Points[i].X.ToString("0.###");main.Rows[i].Cells[3].Value=cage.Points[i].Y.ToString("0.###");}
            tiePairs=TiePairs(geometry,cage,tieMode.Text);if(resetTies){ties.Rows.Clear();foreach(var t in tiePairs)ties.Rows.Add(ties.Rows.Count+1,t.A+1,t.B+1);}
            status.Text=$"{cage.Notation}: As={cage.MainArea:0.###} mm² • geometry preview only. Click bar to select (Ctrl for multiple), review requested minimum/end cover before build.";
        }catch(Exception ex){cage=null;foreach(DataGridViewRow r in main.Rows){r.Cells[2].Value="";r.Cells[3].Value="";}ties.Rows.Clear();status.Text=ex.Message;}
        finally{filling=false;canvas.Invalidate();}
    }
    private float Scale()=>(float)Math.Max(0.01,Math.Min((canvas.Width-70)/geometry.Width,(canvas.Height-70)/geometry.Depth));
    private PointF Project(double x,double y){float k=Scale();return new((float)((canvas.Width-geometry.Width*k)/2+x*k),(float)((canvas.Height-geometry.Depth*k)/2+y*k));}
    private void PaintSection(Graphics g)
    {
        if(cage==null||canvas.Width<80||canvas.Height<80)return;
        g.SmoothingMode=SmoothingMode.AntiAlias;float k=Scale();var a=Project(0,0);float w=(float)geometry.Width*k,h=(float)geometry.Depth*k,inset=(geometry.HoopCover+geometry.Hoop/2f)*k;
        if(geometry.Kind=="CircularColumn"){g.DrawEllipse(Pens.Black,a.X,a.Y,w,h);g.DrawEllipse(Pens.SteelBlue,a.X+inset,a.Y+inset,w-2*inset,h-2*inset);}
        else{g.DrawRectangle(Pens.Black,a.X,a.Y,w,h);g.DrawRectangle(Pens.SteelBlue,a.X+inset,a.Y+inset,w-2*inset,h-2*inset);}
        foreach(var t in tiePairs){var p=cage.Points[t.A];var q=cage.Points[t.B];g.DrawLine(Pens.SlateGray,Project(p.X,p.Y),Project(q.X,q.Y));}
        for(int i=0;i<cage.Points.Length;i++){var p=cage.Points[i];var q=Project(p.X,p.Y);float rad=p.D*k/2;g.FillEllipse(main.Rows[i].Selected?Brushes.Orange:Brushes.Firebrick,q.X-rad,q.Y-rad,2*rad,2*rad);g.DrawString($"{i+1}:T{p.D}",Font,Brushes.Black,q.X+rad,q.Y-rad-13);}
        g.DrawString("Local schematic section • select actual bar",Font,Brushes.Black,10,10);
    }
    private static double Parse(string text)=>double.TryParse(text,NumberStyles.Float,CultureInfo.CurrentCulture,out var value)&&double.IsFinite(value)?value:throw new InvalidDataException("Explicit finite numeric input required.");
    private static Cut CutValue(object? length,object? basis){string s=length?.ToString()?.Trim()??"";return new(s==""?null:Parse(s),basis?.ToString()?.Trim()??"");}
    private void BuildReview()
    {
        Clear();try{
            if(!main.EndEdit()||!ties.EndEdit()||cage==null)throw new InvalidDataException("Complete actual bar geometry and cut inputs.");
            var cuts=main.Rows.Cast<DataGridViewRow>().Select(row=>CutValue(row.Cells[4].Value,row.Cells[5].Value)).ToArray();
            var tc=ties.Rows.Cast<DataGridViewRow>().Select(row=>CutValue(row.Cells[3].Value,row.Cells[4].Value)).ToArray();
            var settings=new Settings(source.Text,Parse(min.Text),Parse(endCover.Text),Parse(first.Text),Parse(last.Text),Parse(density.Text),cuts,CutValue(hoopCut.Text,hoopEvidence.Text),tc,reviewed.Checked,int.Parse(tieDia.Text,CultureInfo.CurrentCulture),tieMode.Text);
            result=Build(geometry,diameters,settings);builtSettings=settings;
            schedule.DataSource=result.Schedule;tabs.SelectedIndex=2;export.Enabled=qty.Enabled=use.Enabled=true;
            status.Text=$"All-pair minimum clear {result.MinClear:0.###} mm; closest main cover {result.MinMainCover:0.###} mm; {result.Levels.Length} hoop planes. Reviewed geometry only. Legacy schedule accepts diameters only, not these reviewed cuts/offsets.";
        }catch(Exception ex){status.Text=ex.Message;}
    }
    private void SaveDrawing()
    {
        if(result==null)return;using var d=new SaveFileDialog{Filter="Printable HTML (*.html)|*.html|Standalone SVG (*.svg)|*.svg|DXF millimetres (*.dxf)|*.dxf",FileName="Reviewed-mixed-perimeter"};
        if(d.ShowDialog(this)!=DialogResult.OK)return;
        string temp=Path.Combine(Path.GetDirectoryName(d.FileName)!,Path.GetRandomFileName());
        try{string ext=d.FilterIndex switch{1=>".html",2=>".svg",_=>".dxf"};if(!Path.GetExtension(d.FileName).Equals(ext,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Use selected file extension.");File.WriteAllText(temp,d.FilterIndex switch{1=>Html(result),2=>Svg(result),_=>Dxf(result)});File.Move(temp,d.FileName,true);}
        catch(Exception ex){status.Text=ex.Message;}finally{File.Delete(temp);}
    }
}
