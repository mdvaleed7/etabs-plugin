using System.Data;
using CSiNET8PluginExample1;
using System.Drawing;
using System.Windows.Forms;

internal static class StiffnessUiChecks
{
    internal static int Run(string? renderOutput)
    {
        int checks = 0;
        void Must(bool b, string text)
        {
            if(!b) throw new InvalidOperationException(text);
            checks++; Console.WriteLine("OK " + text);
        }
        IEnumerable<Control> Tree(Control c) => c.Controls.Cast<Control>().SelectMany(x=>new[]{x}.Concat(Tree(x)));
        using var form = new SetupReviewForm(null!,2);
        form.Size = new Size(1020,620);
        LegacyDialogPresentation.DarkReview(form);
        form.PerformLayout();
        var controls = Tree(form).ToArray();
        Must(LegacyDialogPresentation.IsDark(form) && controls.OfType<DataGridView>().Count()==2, "stiffness dark preview and separate factor comparison grids");
        Must(controls.OfType<Button>().Single(x=>x.Text.StartsWith("Apply preview")).Enabled == false,
            "no Apply without native preview");
        var grids=controls.OfType<DataGridView>().ToArray();
        foreach(var g in grids) Console.WriteLine($"Grid palette: default={g.DefaultCellStyle.BackColor}/{g.DefaultCellStyle.ForeColor}; rows={g.RowsDefaultCellStyle.BackColor}/{g.RowsDefaultCellStyle.ForeColor}; alt={g.AlternatingRowsDefaultCellStyle.BackColor}/{g.AlternatingRowsDefaultCellStyle.ForeColor}");
        Must(grids.All(g=>g.DefaultCellStyle.ForeColor.GetBrightness()<0.25f && g.DefaultCellStyle.BackColor.GetBrightness()>0.8f &&
            g.RowsDefaultCellStyle.ForeColor.GetBrightness()<0.25f && g.AlternatingRowsDefaultCellStyle.ForeColor.GetBrightness()<0.25f &&
            g.AlternatingRowsDefaultCellStyle.BackColor.GetBrightness()>0.7f), "grid contrast explicit for even and alternating rows");
        Must(controls.OfType<Button>().All(b=>!b.UseVisualStyleBackColor && b.FlatAppearance.MouseOverBackColor.GetBrightness()<0.5f),
            "dark hover/focus compatible palette");
        Must(controls.OfType<CheckBox>().All(b=>b.BackColor.GetBrightness()>0.8f && b.ForeColor.GetBrightness()<0.25f),
            "readable stock checkbox including disabled slab");
        var present=typeof(SetupReviewForm).GetMethod("Present",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!;
        var current=new DataTable("current");current.Columns.Add("Factor");current.Rows.Add("1");current.Rows.Add("2");
        present.Invoke(form,new object?[]{current,"Read current factors",null});
        form.InvalidateForCommand(true);
        Must(grids.Any(g=>ReferenceEquals(g.DataSource,current)), "review-only bounds command preserves current factors");
        present.Invoke(form,new object?[]{current,"Preview pending",new Action(()=>throw new InvalidOperationException("Never invoke"))});
        form.InvalidateForCommand(true);
        Must(grids.All(g=>g.DataSource==null) && !controls.OfType<Button>().Single(x=>x.Text.StartsWith("Apply preview")).Enabled,
            "bounds command discards pending write preview");
        var basis = controls.OfType<ComboBox>().Single(x=>x.Items.Contains("Tall Upper Bound"));
        basis.SelectedItem = "Tall Upper Bound";
        Must(controls.OfType<NumericUpDown>().All(x=>!x.Enabled) && !controls.OfType<Button>().Single(x=>x.Text.StartsWith("Apply preview")).Enabled,
            "upper bound generic numeric assignments disabled");
        Must(controls.OfType<Button>().Count(x=>x.Text.Contains("Upper/Lower reviewed variants"))==1, "one nested reviewed bounds route");
        basis.SelectedItem = "Tall ULS";
        Must(controls.OfType<NumericUpDown>().All(x=>!x.Enabled), "IS base profile is reference only until adopted amendment verified");
        basis.SelectedItem = IsStiffnessReview.CustomBasis;
        Must(controls.OfType<TextBox>().Any(x=>x.AccessibleName=="IS effective factors (CSV or KEEP)"&&x.Enabled), "reviewed separate effective DOF preview inputs enabled");
        using var bounds = new TallBoundStudyForm(TallCodeJurisdiction.Indian_IS16700);
        bounds.Size = new Size(960,570); LegacyDialogPresentation.DarkReview(bounds); bounds.PerformLayout();
        Must(LegacyDialogPresentation.IsDark(bounds) && Tree(bounds).OfType<Label>().Any(x=>x.Text.Contains("NOT CHECKED")),
            "nested bounds dark and explicit unverified state");
        var fitted = NativeWindowFit.Fit(new(-2300,-80,-1100,880), new(-1920,0,-800,720),120);
        Must(fitted.left>=-1920 && fitted.top>=0 && fitted.right<=-800 && fitted.bottom<=720,
            "owner-monitor negative coordinate and DPI clamp");
        var sample = new DataTable();
        foreach(var field in new[]{"Section factors","Object before","Object after","Effective (Sec x Obj)"}) sample.Columns.Add(field);
        string vals = string.Join(" / ",Enumerable.Repeat("1",8)), change = string.Join(" / ",Enumerable.Repeat("0.5",8));
        sample.Rows.Add(vals,vals,change,change);
        var detail = ModifierPreviewDetail.Create(sample.Rows[0]);
        Must(detail?.Rows.Count==8 && (string)detail.Rows[4][0]=="I22" && (string)detail.Rows[4][3]=="0.5", "typed frame factor exact preview detail");
        sample.Rows[0][2]="1 / 2";
        Must(ModifierPreviewDetail.Create(sample.Rows[0])==null,"malformed preview detail withheld");
        bool Empty(string version="24.0.0",bool empty=true,int displayRc=1,int rows=0,string[]? fields=null,string[]? summary=null,string[]? available=null)
        {
            string[] ak=available??[];
            return MaterialOverrideEvidence.EmptyFrameTable(version,0,1,[MaterialOverrideEvidence.FrameKey],[MaterialOverrideEvidence.FrameKey],[1],[empty],
                0,ak.Length,ak,ak,Enumerable.Repeat(1,ak.Length).ToArray(),0,4,fields??["Story","Label","UniqueName","Material"],
                displayRc,rows,[null!],[null!],["B1","B2"],summary??["B2","B1"]);
        }
        Must(Empty(),"exact empty frame table and complete roster evidence");
        Must(!Empty(version:"24.1.0") && !Empty(empty:false) && !Empty(displayRc:0) && !Empty(rows:1),"unknown version, nonempty or discrepant display rejected");
        Must(!Empty(fields:["Story","Label","Name","Material"]) && !Empty(summary:["B1"]) && !Empty(available:[MaterialOverrideEvidence.FrameKey]),"schema, incomplete roster and available table conflict rejected");
        Must(MaterialOverrideEvidence.Resolve(1,MaterialOverrideEvidence.Sentinel,true,true,out var resolved,out var reviewOnly)&&resolved=="None"&&reviewOnly,
            "corroborated frame absence yields review-only default");
        Must(!MaterialOverrideEvidence.Resolve(1,MaterialOverrideEvidence.Sentinel,true,false,out _,out _) &&
            !MaterialOverrideEvidence.Resolve(1,"None",true,true,out _,out _) &&
            !MaterialOverrideEvidence.Resolve(1,MaterialOverrideEvidence.Sentinel,false,true,out _,out _),
            "generic failure, modified sentinel and shell fallback held");
        Must(MaterialOverrideEvidence.Resolve(0,"None",false,false,out resolved,out reviewOnly)&&resolved=="None"&&!reviewOnly &&
            MaterialOverrideEvidence.Resolve(0,"Concrete-X",true,false,out resolved,out reviewOnly)&&resolved=="Concrete-X"&&!reviewOnly &&
            !MaterialOverrideEvidence.Resolve(0,"",true,true,out _,out _),"direct explicit None/override preserved; ambiguous blank held");
        if(renderOutput!=null)
        {
            void Save(Form f,string name)
            {
                _ = f.Handle; foreach(var c in Tree(f)) _ = c.Handle; f.PerformLayout(); foreach(var c in Tree(f)) c.PerformLayout();
                using var image = new Bitmap(f.Width,f.Height);
                f.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
                image.Save(Path.Combine(renderOutput,name),System.Drawing.Imaging.ImageFormat.Png);
            }
            Save(form,"stiffness-dark-offscreen.png");
            Save(bounds,"bounds-dark-offscreen.png");
        }
        return checks;
    }
}
