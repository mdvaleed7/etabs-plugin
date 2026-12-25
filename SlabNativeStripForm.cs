using ETABSv1;
using System.Drawing;
using System.Windows.Forms;
namespace CSiNET8PluginExample1;
internal sealed class SlabNativeStripForm:Form
{
    private SlabNativeStripReview.Capture? capture;
    internal SlabNativeStripForm(cSapModel model)
    {
        Text="Native slab strip design output review (read-only)";Width=1150;Height=650;StartPosition=FormStartPosition.CenterParent;
        var notice=new Label{Dock=DockStyle.Top,Height=100,Text=SlabNativeStripReview.Limits+"\r\nReview the saved analyzed model first. Capture does not run design or alter output selection. Native design code and result freshness are not independently established."};
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=44};
        var read=new Button{Text="Capture native output",AutoSize=true};var export=new Button{Text="Save raw JSON evidence",AutoSize=true,Enabled=false};
        var grid=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AutoGenerateColumns=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.DisplayedCells};
        read.Click+=(_,__)=>{capture=null;export.Enabled=false;grid.DataSource=null;
            try{capture=new SlabNativeStripPort(model).Read();grid.DataSource=capture.Rows.ToList();export.Enabled=true;notice.Text=SlabNativeStripReview.Limits+"\r\nCaptured "+capture.Rows.Length+" rows; source: "+capture.SourceJson;}
            catch(Exception ex){MessageBox.Show(this,ex.Message,"Read-only result capture blocked");}};
        export.Click+=(_,__)=>{if(capture==null)return;using var save=new SaveFileDialog{Filter="JSON (*.json)|*.json",FileName="slab-strip-raw-evidence.json",OverwritePrompt=true};if(save.ShowDialog(this)==DialogResult.OK)try{File.WriteAllText(save.FileName,SlabNativeStripReview.WriteJson(capture));}catch(Exception ex){MessageBox.Show(this,ex.Message,"Export failed");}};
        buttons.Controls.Add(read);buttons.Controls.Add(export);Controls.Add(grid);Controls.Add(notice);Controls.Add(buttons);
    }
}
