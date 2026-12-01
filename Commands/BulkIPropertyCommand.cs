using Inventor;
using InventorDxfExporter.UI.Forms;
using InventorApplication = Inventor.Application;

namespace InventorDxfExporter.Commands;

public sealed class BulkIPropertyCommand
{
    private readonly InventorApplication _application;
    private static BulkIPropertyForm? _openForm;

    public BulkIPropertyCommand(InventorApplication application)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
    }

    public void Execute()
    {
        var owner = new InventorWindowOwner(_application.MainFrameHWND);
        if (_openForm is { IsDisposed: false })
        {
            _openForm.Activate();
            return;
        }
        if (_application.ActiveDocument is not AssemblyDocument)
        {
            System.Windows.Forms.MessageBox.Show(owner,
                "Hãy mở file Assembly (.iam) rồi chạy lại lệnh này.",
                "Sửa Iproperty",
                System.Windows.Forms.MessageBoxButtons.OK,
                System.Windows.Forms.MessageBoxIcon.Information);
            return;
        }

        _openForm = new BulkIPropertyForm(_application);
        _openForm.FormClosed += (_, _) => _openForm = null;
        _openForm.Show(owner);
    }
}
