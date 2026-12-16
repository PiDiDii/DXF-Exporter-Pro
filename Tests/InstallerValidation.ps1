[CmdletBinding()]
param(
    [string]$Path,
    [string]$ProductVersion
)

$ErrorActionPreference = 'Stop'
if (-not $Path) {
    $Path = Join-Path $PSScriptRoot '..\dist\InventorDxfExporter-Setup.msi'
}
$Path = (Resolve-Path -LiteralPath $Path).Path
if (-not $ProductVersion) {
    [xml]$project = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '..\InventorDxfExporter.csproj')
    $ProductVersion = $project.Project.PropertyGroup.ProductVersion
}

function Read-MsiRows([string]$Table, [string[]]$Columns) {
    $fields = ($Columns | ForEach-Object { '`' + $_ + '`' }) -join ', '
    $view = $database.OpenView("SELECT $fields FROM ``$Table``")
    try {
        [void]$view.Execute()
        while ($record = $view.Fetch()) {
            $row = @{}
            for ($i = 0; $i -lt $Columns.Count; $i++) {
                $row[$Columns[$i]] = $record.StringData($i + 1)
            }
            [pscustomobject]$row
        }
    }
    finally { [void]$view.Close() }
}

function Assert-Installer([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

# Read only. No installation session or custom actions are started.
$installer = New-Object -ComObject WindowsInstaller.Installer
try {
    $database = $installer.OpenDatabase($Path, 0)
    $summary = $installer.SummaryInformation($Path, 0)
    $properties = @{}
    Read-MsiRows Property Property,Value | ForEach-Object { $properties[$_.Property] = $_.Value }
    Assert-Installer ($properties.ProductVersion -ceq $ProductVersion) 'Phiên bản MSI không khớp.'
    Assert-Installer ($properties.ProductLanguage -eq '1066') 'MSI chưa đặt ngôn ngữ tiếng Việt.'
    Assert-Installer ($properties.Manufacturer -ceq 'PiDiDii' -and $summary.Property(4) -ceq $properties.Manufacturer) 'Sai tác giả.'
    $date = $properties.PackageDate
    [void][DateTime]::ParseExact($date, 'dd/MM/yyyy', [Globalization.CultureInfo]::InvariantCulture)
    Assert-Installer ($summary.Property(3) -like "*$ProductVersion*$date*") 'Thiếu phiên bản hoặc ngày đóng gói trong thuộc tính tệp.'
    $dll = Read-MsiRows File FileName,Version | Where-Object { ($_.FileName -split '\|')[-1] -eq 'InventorDxfExporter.dll' }
    Assert-Installer ($dll.Version -eq "$ProductVersion.0") 'Phiên bản DLL không khớp với MSI.'

    $controls = Read-MsiRows Control Dialog_,Control,Type,Attributes,Text
    $main = $controls | Where-Object Dialog_ -eq SetupDlg
    $visible = $main | Where-Object { [int]$_.Attributes -band 1 }
    $buttons = @($visible | Where-Object Type -eq PushButton)
    Assert-Installer ($buttons.Count -eq 3) 'Màn hình đầu phải hiển thị ba nút.'
    foreach ($label in 'Phiên bản','Ngày đóng gói','Tác giả') {
        Assert-Installer ($visible.Text -ccontains $label) "Thiếu nhãn $label."
    }
    foreach ($field in 'ProductVersion','PackageDate','Manufacturer') {
        Assert-Installer (($visible.Text -join ' ').Contains("[$field]")) "Thiếu thông tin $field."
    }

    $conditions = Read-MsiRows ControlCondition Dialog_,Control_,Action,Condition
    $events = Read-MsiRows ControlEvent Dialog_,Control_,Event,Argument,Condition
    $labels = @{ Install = 'Cài đặt'; Remove = 'Gỡ cài đặt'; Repair = 'Sửa' }
    foreach ($id in $labels.Keys) {
        $button = $buttons | Where-Object Control -eq $id
        Assert-Installer ($button.Text -ceq $labels[$id]) "Sai tên nút $id."
        $disabled = $conditions | Where-Object { $_.Dialog_ -eq 'SetupDlg' -and $_.Control_ -eq $id -and $_.Action -eq 'Disable' }
        $actions = $events | Where-Object { $_.Dialog_ -eq 'SetupDlg' -and $_.Control_ -eq $id }
        if ($id -eq 'Install') {
            Assert-Installer ($disabled.Condition -eq 'Installed' -and $actions.Argument -contains 'InstallDirDlg') 'Sai luồng cài đặt.'
        }
        else {
            Assert-Installer ($disabled.Condition -eq 'NOT Installed' -and $actions.Argument -contains 'VerifyReadyDlg') "Sai luồng $id."
            $mode = $actions | Where-Object Event -eq '[WixUI_InstallMode]'
            Assert-Installer ($mode.Argument -eq $id -and $mode.Condition -eq 'Installed') "Sai thao tác $id."
        }
    }
    $messages = Read-MsiRows ActionText Action,Description
    foreach ($step in (Read-MsiRows InstallExecuteSequence Action)) {
        Assert-Installer ($messages.Action -contains $step.Action) "Thiếu thông báo tiến trình cho $($step.Action)."
    }
    $titles = Read-MsiRows Dialog Title
    $errors = Read-MsiRows Error Message
    $strings = $controls.Text + $titles.Title + $errors.Message + $messages.Description
    $english = $strings -match '\b(Setup Wizard|Next|Back|Finish|Cancel|Install|Repair|Remove|Retry|Please wait|Error|Failed)\b'
    Assert-Installer (-not $english) "Còn nội dung tiếng Anh trong bộ cài $english"
    Write-Host "Đã kiểm tra thông tin, giao diện và thao tác của MSI $ProductVersion ngày $date."
}
finally {
    foreach ($item in $summary, $database, $installer) {
        if ($null -ne $item) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($item) }
    }
}
