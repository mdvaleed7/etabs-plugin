using System.Text.Json;
using System.Windows.Forms;
namespace CSiNET8PluginExample1;

internal sealed class TallBoundStudyForm : Form
{
    internal TallBoundStudyForm(TallCodeJurisdiction jurisdiction)
    {
        Text="Bound model sensitivity – review only"; Size=new Size(1060,620); MinimumSize=new Size(620,390); StartPosition=FormStartPosition.CenterParent;
        var top=new FlowLayoutPanel { Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(10) };
        var scope=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList,Width=220 };
        scope.Items.AddRange(["Podium / backstay","Foundation flexibility"]);
        scope.SelectedIndex=0;
        var note=new TextBox {Dock=DockStyle.Top,Height=135,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical};
        var grid=new DataGridView {Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
        var state=new Label {Dock=DockStyle.Bottom,Height=68,Padding=new Padding(8),AutoEllipsis=true};
        var import=new Button {Text="Review variant manifest JSON…",AutoSize=true};
        var template=new Button {Text="Save empty manifest template…",AutoSize=true};
        var opts=new JsonSerializerOptions{WriteIndented=true,PropertyNameCaseInsensitive=true};
        TallSensitivityKind Kind()=>scope.SelectedIndex==0?TallSensitivityKind.PodiumBackstay:TallSensitivityKind.FoundationFlexibility;
        void RefreshPlan(){note.Text=$"{jurisdiction} – verify adopted code/edition and applicability. No model changes.\r\n"+TallBoundStudy.Plan(Kind());grid.DataSource=null;state.Text="NOT CHECKED – supply independently verified variant data.";}
        scope.SelectedIndexChanged+=(_,_)=>RefreshPlan();
        template.Click+=(_,_)=>{
            using var save=new SaveFileDialog{Filter="JSON manifest|*.json",FileName="BoundStudy.template.json",OverwritePrompt=true};
            if(save.ShowDialog(this)!=DialogResult.OK)return;
            try{
                TallBoundVariant Blank(string label)=>new(label,"","","","","","",false,"",[],[]);
                File.WriteAllText(save.FileName,JsonSerializer.Serialize(new TallBoundStudyInput(Kind(),"","",Blank("Upper"),Blank("Lower")),opts));
                state.Text="Empty template saved. Fill from reviewed source and native results; blank values do not imply checks.";
            }catch(Exception ex){state.Text=ex.Message;}
        };
        import.Click+=(_,_)=>{
            using var open=new OpenFileDialog{Filter="JSON manifest|*.json"};
            if(open.ShowDialog(this)!=DialogResult.OK)return;
            grid.DataSource=null;state.Text="NOT CHECKED";
            try{
                if(new FileInfo(open.FileName).Length>16*1024*1024) throw new InvalidDataException("Manifest file size limit exceeded.");
                var model=JsonSerializer.Deserialize<TallBoundStudyInput>(File.ReadAllText(open.FileName),opts);
                if(model is null||model.Kind!=Kind())throw new InvalidDataException("Manifest does not match selected study.");
                var result=TallBoundStudy.Compare(model);
                grid.DataSource=result.Envelopes.ToArray();state.Text=result.Status+" – "+result.Reason;
            }catch(Exception ex){state.Text="NOT CHECKED – "+ex.Message;}
        };
        top.Controls.AddRange([scope,template,import]);
        if(jurisdiction==TallCodeJurisdiction.Indian_IS16700)
        {
            var plan=new Button{Text="Build exact IS podium/backstay paired plan…",AutoSize=true};plan.Click+=(_,_)=>{using var dialog=new IsBackstayBoundPlanForm();dialog.ShowDialog(this);};top.Controls.Add(plan);
            scope.SelectedIndexChanged+=(_,_)=>plan.Enabled=Kind()==TallSensitivityKind.PodiumBackstay;
        }
        Controls.Add(grid);Controls.Add(note);Controls.Add(top);Controls.Add(state);
        RefreshPlan();UiTheme.Apply(this);
    }
}
