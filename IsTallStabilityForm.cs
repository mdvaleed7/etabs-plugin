using System.Globalization;
using System.Text;
namespace CSiNET8PluginExample1;
internal sealed class IsTallStabilityForm:Form
{
    internal IsTallStabilityForm()
    {
        Text="IS16700:2023 base stability, overturning and sliding — reviewed evidence";Size=new(1300,810);MinimumSize=new(940,650);
        static TextBox Box(int w)=>new(){Width=w};
        static TextBox Sheet()=>new(){Dock=DockStyle.Fill,Multiline=true,AcceptsTab=true,WordWrap=false,ScrollBars=ScrollBars.Both};
        var hash=Box(430);var adopted=Box(350);var source=Box(350);
        var stories=Sheet();var cases=Sheet();var actions=Sheet();var bases=Sheet();var strength=Sheet();
        var reviewed=new CheckBox{AutoSize=true,Text="Reviewed exact complete source, concurrent signed design actions, appropriate case basis and independently reviewed prescribed foundation resisting state"};
        var status=new Label{Dock=DockStyle.Bottom,Height=67};
        static DataGridView G()=>new(){Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
        var gStory=G();var gBase=G();var gGov=G();var gAdj=G();var gBasis=G();
        var top=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new(5),WrapContents=true};
        void Add(string s,Control c){top.Controls.Add(new Label{Text=s,AutoSize=true});top.Controls.Add(c);}
        Add("Original saved model SHA256",hash);Add("Adopted IS edition/amendment evidence",adopted);Add("Actual model, case and analysis source evidence",source);top.Controls.Add(reviewed);
        var tabs=new TabControl{Dock=DockStyle.Fill};
        void Tab(string s,TextBox x,string description)=>tabs.TabPages.Add(new TabPage(s){Controls={x,new Label{Dock=DockStyle.Top,Height=90,Text=description}}});
        Tab("Story elevations",stories,"TSV: exact story/physical base name | elevation m. Include actual base and all levels with no missing, repeated or ambiguous elevations.");
        Tab("Declared case roster",cases,"TSV: Wind/Earthquake | X/Y | +/- | exact signed case ID | reviewed applicability/source evidence. Include all relevant cases for both directions and signs. Earthquake stories use exact same signed design state, no response envelope pseudo-concurrency.");
        Tab("Concurrent earthquake story TSV",actions,"TSV: upper story | lower adjacent story | X/Y | +/- | exact case ID | total reviewed design vertical P kN (compression +) | upper signed displacement m | lower signed displacement m | signed design shear kN in same physical convention | reviewed R | exact saved SHA256 | concurrent source evidence. Include every interval and declared earthquake case. Do not mix maxima or assume R for wind.");
        Tab("Foundation overturning/sliding TSV",bases,"TSV: Wind/Earthquake | X/Y | +/- | exact case | UnfactoredWind or UnscaledDesignEarthquake | signed unscaled overturning moment kNm | signed unscaled lateral force kN | reviewed resisting moment kNm | reviewed sliding resistance kN | saved SHA256 | prescribed load state, pivot/soil/resistance source evidence. Earthquake design input is amplified once internally, never paste already 2.5-scaled demand.");
        Tab("Optional adjacent capacity TSV",strength,"TSV: exact story above base | X/Y | independently reviewed lateral stiffness kN/m | independently reviewed lateral strength kN | compatible analytical/capacity basis. Blank means NOT CHECKED, no substitution of analysis demand for strength.");
        foreach(var x in new[]{("Story stability",gStory),("Base stability",gBase),("Governing exact cases",gGov),("Adjacent stiffness/strength",gAdj),("Source basis",gBasis)})tabs.TabPages.Add(new TabPage(x.Item1){Controls={x.Item2}});
        var build=new Button{Text="Review IS base stability",AutoSize=true};var export=new Button{Text="Complete register HTML…",AutoSize=true,Enabled=false};
        top.Controls.AddRange([build,export]);IsTallStabilityReview.Result? current=null;
        void Clear(){current=null;gStory.DataSource=gBase.DataSource=gGov.DataSource=gAdj.DataSource=gBasis.DataSource=null;export.Enabled=false;}
        foreach(var t in new[]{hash,adopted,source,stories,cases,actions,bases,strength})t.TextChanged+=(_,_)=>{reviewed.Checked=false;Clear();};
        reviewed.CheckedChanged+=(_,_)=>{if(!reviewed.Checked)Clear();};
        static string[][] Rows(string input,int fields){var r=input.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries).Select(x=>x.Split('\t').Select(y=>y.Trim()).ToArray()).ToArray();if(r.Length==0||r.Any(x=>x.Length!=fields||x.Any(string.IsNullOrWhiteSpace)))throw new InvalidDataException("Complete exact TSV row count required.");return r;}
        static double N(string s)=>double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out double d)&&double.IsFinite(d)?d:throw new InvalidDataException("Use finite dot-decimal values.");
        build.Click+=(_,_)=>{Clear();try
        {
            var st=Rows(stories.Text,2).Select(x=>new IsTallStabilityReview.Story(x[0],N(x[1]))).ToArray();
            var cs=Rows(cases.Text,5).Select(x=>new IsTallStabilityReview.DemandCase(x[0],x[1],x[2],x[3],x[4])).ToArray();
            var a=Rows(actions.Text,12).Select(x=>new IsTallStabilityReview.StoryAction(x[0],x[1],x[2],x[3],x[4],N(x[5]),N(x[6]),N(x[7]),N(x[8]),N(x[9]),x[10],x[11])).ToArray();
            var b=Rows(bases.Text,11).Select(x=>new IsTallStabilityReview.BaseAction(x[0],x[1],x[2],x[3],x[4],N(x[5]),N(x[6]),N(x[7]),N(x[8]),x[9],x[10])).ToArray();
            var s=string.IsNullOrWhiteSpace(strength.Text)?null:Rows(strength.Text,5).Select(x=>new IsTallStabilityReview.Strength(x[0],x[1],N(x[2]),N(x[3]),x[4])).ToArray();
            current=IsTallStabilityReview.Build(new(hash.Text,adopted.Text,source.Text,st,cs,a,b,s,reviewed.Checked));
            gStory.DataSource=current.StoryChecks;gBase.DataSource=current.BaseChecks;gGov.DataSource=current.Governing;gAdj.DataSource=current.Adjacency;gBasis.DataSource=current.Basis;tabs.SelectedIndex=7;export.Enabled=true;
            status.Text="IS16700:2023 base signed review: independent story coefficient/design drift, prescribed overturning/sliding and optional adjacent ratios. Second order effects always required. Amendment1 (2025), source loads/soil and full code compliance NOT CHECKED.";
        }catch(Exception ex){status.Text=ex.Message;}};
        export.Click+=(_,_)=>{if(current==null)return;using var d=new SaveFileDialog{Filter="Reviewed HTML|*.html",FileName="IS16700-base-stability.html"};if(d.ShowDialog(this)!=DialogResult.OK)return;try
        {
            var text=new StringBuilder("<!doctype html><html><meta charset='utf-8'><title>IS stability review</title><h1>IS16700:2023 base reviewed stability — NOT FOR CONSTRUCTION</h1>");
            using var wr=new StringWriter(text,CultureInfo.InvariantCulture);
            foreach(var t in new[]{current.Governing,current.StoryChecks,current.BaseChecks,current.Adjacency,current.Basis})ScheduleExport.WriteReportTable(wr,t.TableName,ScheduleExport.Rows(t),"Base reference and independently reviewed source only.");
            File.WriteAllText(d.FileName,text.Append("</html>").ToString(),new UTF8Encoding(false));
        }catch(Exception ex){status.Text=ex.Message;}};
        Controls.AddRange([tabs,top,status]);UiTheme.Apply(this);
    }
}
