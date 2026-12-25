using ETABSv1;
using System.Data;
using System.Globalization;
using System.Text;
using M=CSiNET8PluginExample1.MeshDesignerEngine;
using FoundationDesigner.Core.Meshing;
namespace CSiNET8PluginExample1;
/// <summary>Read-only shell mesh preview with report export.</summary>
internal sealed class MeshDesignerStudioForm : Form
{
    private readonly EtabsMeshReadPort? port;
    private readonly ComboBox area=new(){DropDownStyle=ComboBoxStyle.DropDown,Width=150};
    private readonly TextBox target=new(){Text="0.50",Width=65},minimum=new(){Text="0.02",Width=65},aspect=new(){Text="12",Width=65},cap=new(){Text="4096",Width=65};
    private readonly TextBox u=new(){Width=110},v=new(){Width=110},ub=new(){Width=145},vb=new(){Width=145};
    private readonly TextBox report=new(){Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,WordWrap=false,Dock=DockStyle.Fill};
    private readonly Panel drawing=new(){Dock=DockStyle.Fill,BackColor=Color.White};
    private readonly TextBox width=new(){Text="6",Width=55},height=new(){Text="4",Width=55},hole=new(){Width=145,PlaceholderText="u0,u1,v0,v1"};
    private readonly Button copy=new(){Text="Copy U/V sizes",AutoSize=true,Enabled=false},export=new(){Text="Export cells…",AutoSize=true,Enabled=false};
    private M.Preview? preview;
    private ConformingTensorMesh.Plan? manualPlan;
    internal MeshDesignerStudioForm(cSapModel? model)
    {
        port=model==null?null:new(model);Text="OptiStruct Mesh Designer / QA • Read-only preview";Width=1120;Height=775;MinimumSize=new(850,600);
        var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Padding=new Padding(8)};
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,43));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,75));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute,74));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,43));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,48));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var banner=new Label{Dock=DockStyle.Fill,Text="MESH DESIGNER  |  Planar shell preview and existing native element audit. No model changes or analysis runs.",BackColor=UiTheme.NavyDark,ForeColor=Color.White,Padding=new Padding(10),Font=new Font("Segoe UI",11,FontStyle.Bold)};
        layout.Controls.Add(banner,0,0);
        var top=Flow();Add(top,"Unique area ID",area);var reload=new Button{Text="Reload area IDs",AutoSize=true};top.Controls.Add(reload);
        var selected=new Button{Text="Use ETABS selection",AutoSize=true};top.Controls.Add(selected);
        Add(top,"Target (m)",target);Add(top,"Min (m)",minimum);Add(top,"Max aspect",aspect);Add(top,"Cell cap",cap);layout.Controls.Add(top,0,1);
        var local=Flow();Add(local,"Exact U (m; comma)",u);Add(local,"Exact V (m; comma)",v);Add(local,"U bands (from,to,max; ...)",ub);Add(local,"V bands (from,to,max; ...)",vb);layout.Controls.Add(local,0,2);
        var manual=Flow();Add(manual,"Manual U (m)",width);Add(manual,"V (m)",height);Add(manual,"Opening U0,U1,V0,V1 (optional)",hole);
        var manualRun=new Button{Text="Preview dimensions",AutoSize=true};manual.Controls.Add(manualRun);layout.Controls.Add(manual,0,3);
        var action=Flow();var run=new Button{Text="Read model + preview",AutoSize=true};
        action.Controls.AddRange([run,copy,export,new Label{Text="U/V from first corner. Copy sizes excludes openings.",AutoSize=true,Padding=new Padding(0,8,0,0)}]);
        layout.Controls.Add(action,0,4);
        copy.Click+=(_,_)=>{
            if(preview?.Plan is not {} plan)return;
            width.Text=(plan.U[^1]-plan.U[0]).ToString("R",CultureInfo.InvariantCulture);
            height.Text=(plan.V[^1]-plan.V[0]).ToString("R",CultureInfo.InvariantCulture);
            hole.Clear();Clear("Manual sizes only. Re-enter any openings and review refinement bands before previewing.");
        };
        export.Click+=(_,_)=>{
            if((preview?.Plan??manualPlan) is not {} plan)return;
            try{
                var basis=new DataTable("Preview inputs");basis.Columns.Add("Input");basis.Columns.Add("Value");
                basis.Rows.Add("Area",preview==null?"Manual rectangle":area.Text);
                basis.Rows.Add("U/V bounds (m)",FormattableString.Invariant($"{plan.U[0]} to {plan.U[^1]} / {plan.V[0]} to {plan.V[^1]}"));
                if(preview==null)basis.Rows.Add("Opening (m)",hole.Text);
                basis.Rows.Add("Target / minimum (m)",target.Text+" / "+minimum.Text);
                basis.Rows.Add("Maximum aspect / cell cap",aspect.Text+" / "+cap.Text);
                basis.Rows.Add("Exact U / V (m)",u.Text+" / "+v.Text);
                basis.Rows.Add("Bands U / V (m)",ub.Text+" / "+vb.Text);
                foreach(var line in report.Lines)basis.Rows.Add("Preview",line);
                ScheduleExport.Save(this,Cells(plan),basis);
            }catch(Exception ex){MessageBox.Show(this,ex.Message,"Mesh export");}
        };
        var split=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1};split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,52));split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,48));
        split.Controls.Add(drawing,0,0);split.Controls.Add(report,1,0);layout.Controls.Add(split,0,5);Controls.Add(layout);
        foreach(var box in new[]{target,minimum,aspect,cap,u,v,ub,vb,width,height,hole})box.TextChanged+=(_,_)=>Clear("Inputs changed. Read model + preview again.");
        area.TextChanged+=(_,_)=>Clear("Area changed. Read model + preview again.");
        reload.Enabled=selected.Enabled=run.Enabled=area.Enabled=port!=null;
        selected.Click+=(_,_)=>{try{area.Text=(port??throw new InvalidOperationException("Connect ETABS first.")).SelectedArea();
            Clear("Selected area ID received. Read model + preview to verify geometry.");}catch(Exception ex){Clear("NOT_CHECKED: "+ex.Message);}};
        reload.Click+=(_,_)=>Reload();run.Click+=(_,_)=>Run();manualRun.Click+=(_,_)=>RunManual();
        drawing.Paint+=(_,e)=>Draw(e.Graphics);drawing.Resize+=(_,_)=>drawing.Invalidate();Shown+=(_,_)=>{if(port!=null)Reload();else Clear("Manual preview available without ETABS.");};
        UiTheme.Apply(this);
    }
    private static FlowLayoutPanel Flow()=>new(){Dock=DockStyle.Fill,WrapContents=true,AutoScroll=true};
    private static void Add(FlowLayoutPanel p,string name,Control c){p.Controls.Add(new Label{Text=name,AutoSize=true,Margin=new Padding(5,8,2,2)});p.Controls.Add(c);}
    private void Clear(string why){copy.Enabled=export.Enabled=false;preview=null;manualPlan=null;report.Text=why;drawing.Invalidate();}
    private void Reload()
    {
        Clear("Loading read-only unique area roster...");UseWaitCursor=true;
        try{
            var value=area.Text;var names=(port??throw new InvalidOperationException("Connect ETABS first.")).AreaNames();area.Items.Clear();area.Items.AddRange(names.Cast<object>().ToArray());
            area.Text=names.Contains(value,StringComparer.Ordinal)?value:"";
            Clear($"{names.Length:N0} unique area IDs available. Select the exact floor or wall and preview; openings cannot be targets.");
        }catch(Exception ex){Clear("NOT_CHECKED: "+ex.Message);}finally{UseWaitCursor=false;}
    }
    private static double Value(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out var x)&&double.IsFinite(x)?x:throw new FormatException("Use finite invariant-culture numeric values, for example 0.5.");
    private static double[] Points(string s)=>string.IsNullOrWhiteSpace(s)?[]:s.Split(',').Select(Value).ToArray();
    private static ConformingTensorMesh.Band[] Bands(string s)=>string.IsNullOrWhiteSpace(s)?[]:s.Split(';').Select(b=>{
        var x=Points(b);if(x.Length!=3)throw new FormatException("Each refinement band requires from,to,max (m).");return new ConformingTensorMesh.Band(x[0],x[1],x[2]);}).ToArray();
    private M.Request ReadRequest()
    {
        if(!int.TryParse(cap.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out var n))throw new FormatException("Cell cap must be an integer.");
        return new M.Request(Value(target.Text),Value(minimum.Text),Value(aspect.Text),n,Points(u.Text),Points(v.Text),Bands(ub.Text),Bands(vb.Text));
    }
    private void RunManual()
    {
        Clear("Manual dimensions; no ETABS model evidence.");
        try
        {
            double[] h=Points(hole.Text);
            if(h.Length!=0&&h.Length!=4)throw new FormatException("Opening requires U0,U1,V0,V1.");
            manualPlan=M.PreviewRectangle(Value(width.Text),Value(height.Text),h.Length==0?null:(h[0],h[1],h[2],h[3]),ReadRequest());
            report.Text=$"MANUAL PREVIEW ONLY\r\n{manualPlan.Cells.Count} solid cells; solid {manualPlan.SolidAreaM2:G8} m²; opening {manualPlan.VoidAreaM2:G8} m².\r\nMinimum interval {manualPlan.MinimumIntervalM:G8} m; maximum aspect {manualPlan.LargestAspectRatio:G8}.\r\nNo native connectivity or convergence checked.";
            export.Enabled=true;drawing.Invalidate();
        }
        catch(Exception ex){Clear("NOT_CHECKED: "+ex.Message);}
    }
    private void Run()
    {
        Clear("Reading exact live model identity and scoped geometry twice. No assignments, unlock, save or solve.");UseWaitCursor=true;
        try{
            var request=ReadRequest();
            var snapshot=M.ReadVerified(port??throw new InvalidOperationException("Connect ETABS first."),area.Text.Trim());preview=M.Plan(snapshot,request);var s=snapshot.Scope.Shell;var p=preview.Plan;
            var text=new StringBuilder();text.AppendLine(preview.Status).AppendLine("Saved model: "+snapshot.Model.Path)
                .AppendLine($"ETABS {snapshot.Model.Version} | {snapshot.Model.Units} | locked={snapshot.Model.Locked}")
                .AppendLine("Saved disk SHA256: "+snapshot.Model.DiskSha256).AppendLine("Readback scope SHA256: "+snapshot.ScopeSha256)
                .AppendLine($"Area {s.Id} / {s.Label} / {s.Story} | {s.Type} | {s.Property} | native axis {s.NativeAxisDeg:G6} degrees, advanced={s.AdvancedAxes}")
                .AppendLine($"Planned solid cells {p.Cells.Count:N0}, tensor cells {p.TensorCellCount:N0}; U/V stations {p.U.Count}/{p.V.Count}")
                .AppendLine($"Solid area {p.SolidAreaM2:G8} m2, void area {p.VoidAreaM2:G8} m2")
                .AppendLine($"Minimum interval {p.MinimumIntervalM:G5} m; max planned aspect {p.LargestAspectRatio:G5}")
                .AppendLine("Native: "+snapshot.Scope.NativeStatus);
            if(preview.Native is { } m)text.AppendLine($"{m.Status}. {m.Elements} elements / {m.Nodes} nodes, area {m.AreaM2:G8} vs {m.ExpectedAreaM2:G8} m2, min edge {m.MinimumEdgeM:G5} m, edge ratio {m.MaximumEdgeRatio:G5}.").AppendLine("Actual mesh SHA256: "+m.MeshSha256);
            if(preview.Native is { } observed&&observed.Elements!=p.Cells.Count)text.AppendLine("Native count differs from geometric preview; native mesh settings were not applied.");
            text.AppendLine("Mesh setting tables (observed fields only; no writable contract inferred):");
            foreach(var t in snapshot.Scope.Settings){
                text.AppendLine($"{t.Key}, schema version {t.Version?.ToString()??"?"}: {t.Status}");
                text.AppendLine(string.Join(" | ",t.Fields.Select((field,i)=>field+(i<t.Units.Length&&!string.IsNullOrWhiteSpace(t.Units[i])?$" [{t.Units[i]}]":""))));
                foreach(var row in t.Rows.Take(12))text.AppendLine(string.Join(" | ",row));
                if(t.Rows.Count>12)text.AppendLine("Additional rows not rendered.");
            }
            text.AppendLine("Curvature, offsets, releases, diaphragms, pier/spandrel mapping, adjacent shell/beam interfaces and required load-path checks need separate native qualification. This is a geometric chord preview, not an engineering acceptance or actual mesh assignment.");
            report.Text=text.ToString();copy.Enabled=export.Enabled=true;drawing.Invalidate();
        }catch(Exception ex){Clear("NOT_CHECKED / HOLD: "+ex.Message);}finally{UseWaitCursor=false;}
    }
    internal static DataTable Cells(ConformingTensorMesh.Plan plan)
    {
        var table=new DataTable("Mesh preview - solid cells");
        table.Columns.Add("Cell",typeof(int));
        foreach(string field in new[]{"U0 (m)","U1 (m)","V0 (m)","V1 (m)"})table.Columns.Add(field,typeof(double));
        foreach(var cell in plan.Cells)
        {
            var a=cell.Corners[0];var b=cell.Corners[2];
            table.Rows.Add(table.Rows.Count+1,a.U,b.U,a.V,b.V);
        }
        return table;
    }
    private void Draw(Graphics g)
    {
        var p=preview?.Plan??manualPlan;
        if(p is null){g.DrawString("Enter dimensions or read an ETABS shell.",Font,Brushes.DimGray,new PointF(16,16));return;}
        float margin=25;double du=p.U[^1]-p.U[0],dv=p.V[^1]-p.V[0];
        double scale=Math.Max(0,Math.Min((drawing.ClientSize.Width-2*margin)/du,(drawing.ClientSize.Height-2*margin)/dv));if(scale<=0)return;
        float x(double k)=>(float)(margin+(k-p.U[0])*scale);float y(double k)=>(float)(margin+(p.V[^1]-k)*scale);
        using var brush=new SolidBrush(Color.FromArgb(215,234,249));using var pen=new Pen(Color.FromArgb(65,112,151),1);using var anchor=new SolidBrush(Color.DarkOrange);
        foreach(var c in p.Cells){
            var a=c.Corners[0];var b=c.Corners[2];float xx=x(a.U),yy=y(b.V),w=x(b.U)-xx,h=y(a.V)-yy;
            g.FillRectangle(brush,xx,yy,w,h);g.DrawRectangle(pen,xx,yy,w,h);
        }
        foreach(var n in p.Cells.SelectMany(c=>c.Corners).Where(n=>n.SourceJoint!=null).Distinct())
            g.FillEllipse(anchor,x(n.U)-2,y(n.V)-2,4,4);
        g.DrawString("Geometric U/V preview • orange: observed source joint",Font,Brushes.DimGray,margin,3);
    }
}
