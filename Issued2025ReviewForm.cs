using System.Text.Json;
using System.Windows.Forms;
namespace CSiNET8PluginExample1;
internal sealed class Issued2025ReviewForm : Form
{
    internal Issued2025ReviewForm()
    {
        Text="IS 1893 issued 2025 – limited evidence review";Size=new Size(1150,700);
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(8)};
        var save=new Button{Text="Save empty evidence template…",AutoSize=true};
        var open=new Button{Text="Review evidence JSON…",AutoSize=true};
        var notes=new TextBox{Dock=DockStyle.Top,ReadOnly=true,Multiline=true,Height=80,Text="Review ONLY. Enter consecutive modal roster with separately reviewed principal axes/tran­slation classifications; do not substitute first three overall modes. Report the actual displacement basis, not an invented force-scaled ratio. Current amendment/adopted edition/applicability and native extraction remain NOT CHECKED. No model edits."};
        var grid=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
        var status=new Label{Dock=DockStyle.Bottom,Height=44,Padding=new Padding(6),Text="NOT CHECKED: evidence required."};
        var opt=new JsonSerializerOptions{WriteIndented=true,PropertyNameCaseInsensitive=true};
        opt.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        save.Click+=(_,_)=>{
            using var d=new SaveFileDialog{Filter="JSON|*.json",FileName="IS1893_2025_evidence.template.json",OverwritePrompt=true};
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            try{File.WriteAllText(d.FileName,JsonSerializer.Serialize(new Issued2025Evidence("","III","","","","",[],"",Issued2025DriftMethod.Unknown,"","",[],[]),opt));
                status.Text="Empty template saved. No data implied.";}catch(Exception e){status.Text=e.Message;}
        };
        open.Click+=(_,_)=>{
            using var d=new OpenFileDialog{Filter="JSON|*.json"};
            if(d.ShowDialog(this)!=DialogResult.OK)return;
            grid.DataSource=null;status.Text="NOT CHECKED";
            try{if(new FileInfo(d.FileName).Length>12*1024*1024)throw new InvalidDataException("Evidence file too large.");
                var model=JsonSerializer.Deserialize<Issued2025Evidence>(File.ReadAllText(d.FileName),opt);
                grid.DataSource=Issued2025Review.Review(model).ToArray();
                status.Text="Numerical references reviewed only; no current-code compliance or native result claim.";
            }catch(Exception e){status.Text="NOT CHECKED – "+e.Message;}
        };
        buttons.Controls.AddRange([save,open]);Controls.Add(grid);Controls.Add(notes);Controls.Add(buttons);Controls.Add(status);UiTheme.Apply(this);
    }
}
