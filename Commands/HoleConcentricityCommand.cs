using Inventor;
using InventorDxfExporter.UI.Forms;
using InventorApplication = Inventor.Application;

namespace InventorDxfExporter.Commands;

public sealed class HoleConcentricityCommand
{
    private readonly InventorApplication _application;
    private static HoleConcentricityForm? _openForm;

    public HoleConcentricityCommand(InventorApplication application)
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
                "Kiểm tra đồng tâm lỗ",
                System.Windows.Forms.MessageBoxButtons.OK,
                System.Windows.Forms.MessageBoxIcon.Information);
            return;
        }

        _openForm = new HoleConcentricityForm(_application);
        _openForm.FormClosed += (_, _) => _openForm = null;
        _openForm.Show(owner);
    }
}
