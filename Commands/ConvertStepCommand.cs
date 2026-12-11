using Inventor;
using InventorDxfExporter.Core;
using InventorDxfExporter.Services;
using InventorDxfExporter.Settings;
using InventorDxfExporter.UI.Forms;
using System.Windows.Forms;
using InventorApplication = Inventor.Application;

namespace InventorDxfExporter.Commands;

public sealed class ConvertStepCommand
{
    private readonly InventorApplication _application;
    private readonly ExportSettingsStore _settingsStore = new();
    private readonly ServiceContainer _services;
    public ConvertStepCommand(InventorApplication application) { _application = application; _services = new ServiceContainer(application); }

    public void Execute()
    {
        var owner = new InventorWindowOwner(_application.MainFrameHWND);
        if (_application.ActiveDocument is not AssemblyDocument assembly)
        {
            MessageBox.Show(owner, "Convert STEP chỉ chạy trên Assembly.", "Convert STEP", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var settings = _settingsStore.Load();
        using var form = new ConvertStepForm(settings);
        if (form.ShowDialog(owner) != DialogResult.OK) return;
        form.ApplyTo(settings); _settingsStore.Save(settings);
        OperationResult result;
        using (var progress = new OperationProgressForm("Convert STEP", owner))
        {
            progress.Show(owner); progress.Refresh();
            try { result = _services.Convert.Convert(assembly, settings, progress); }
            catch (OperationCanceledException)
            {
                progress.MarkCanceled();
                progress.Close();
                MessageBox.Show(owner, "Đã hủy Convert STEP.", "Convert STEP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            catch (Exception ex)
            {
                progress.Close();
                MessageBox.Show(owner, "Convert bị lỗi: " + ex.Message, "Convert STEP", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            progress.Close();
        }
        var summary = $"Thành công: {result.Success}   ·   Bỏ qua: {result.Skipped}   ·   Lỗi: {result.Errors}";
        var details = string.Join(System.Environment.NewLine, result.Messages);
        if (!string.IsNullOrWhiteSpace(result.LogFile))
            details = $"Nhật ký: {result.LogFile}\r\n\r\n" + details;
        UiStyles.ShowOperationResult(owner, "Kết quả chuyển đổi STEP", summary, details,
            System.IO.Path.GetDirectoryName(result.LogFile));
    }
}
