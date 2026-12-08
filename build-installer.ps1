[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$InventorBinPath = 'C:\Program Files\Autodesk\Inventor 2027\Bin',
    [string]$OutputDirectory = '',
    [string]$ProductVersion = ''
)

$ErrorActionPreference = 'Stop'

$scriptRoot = $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($scriptRoot)) {
    $scriptPath = $MyInvocation.MyCommand.Path
    if (-not [string]::IsNullOrWhiteSpace($scriptPath)) {
        $scriptRoot = Split-Path -Parent $scriptPath
    }
    else {
        $scriptRoot = (Get-Location).Path
    }
}
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $scriptRoot 'dist'
}

$project = Join-Path $scriptRoot 'InventorDxfExporter.csproj'
if (-not (Test-Path -LiteralPath $project)) {
    throw "Cannot find InventorDxfExporter.csproj. Run this script from the project directory or specify its script path."
}
if ([string]::IsNullOrWhiteSpace($ProductVersion)) {
    [xml]$projectXml = Get-Content -Raw -LiteralPath $project
    $ProductVersion = $projectXml.Project.PropertyGroup |
        ForEach-Object { $_.ProductVersion } |
        Where-Object { -not [string]::IsNullOrWhiteSpace($_) } |
        Select-Object -First 1
}
if ($ProductVersion -notmatch '^\d+\.\d+\.\d+$') {
    throw 'ProductVersion must have three numeric parts, for example 1.0.0.'
}
$versionParts = $ProductVersion.Split('.') | ForEach-Object { [int]$_ }
if ($versionParts[0] -gt 255 -or $versionParts[1] -gt 255 -or $versionParts[2] -gt 65535) {
    throw 'ProductVersion parts must not exceed 255.255.65535.'
}

$wixProject = Join-Path $scriptRoot 'Installer\InventorDxfExporter.Setup.wixproj'
$interop = Join-Path $InventorBinPath 'Autodesk.Inventor.Interop.dll'
if (-not (Test-Path $interop)) {
    throw "Inventor interop was not found: $interop. Install Inventor 2027 or pass -InventorBinPath."
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw '.NET SDK was not found in PATH. Install the .NET 10 SDK.'
}

$stagingRoot = Join-Path $env:TEMP ("InventorDxfExporter-Msi-" + [guid]::NewGuid().ToString('N'))
$payloadDirectory = Join-Path $stagingRoot 'payload'
$addinIntermediateDirectory = Join-Path $stagingRoot 'addin-obj'
$payloadWxs = Join-Path $stagingRoot 'PayloadFiles.wxs'
$wixOutputDirectory = Join-Path $stagingRoot 'wix-bin'
$wixIntermediateDirectory = Join-Path $stagingRoot 'wix-obj'
$installPackage = Join-Path $OutputDirectory 'InventorDxfExporter-Setup.msi'

try {
    New-Item -ItemType Directory -Path $payloadDirectory -Force | Out-Null
    $msbuildProperty = "-p:InventorBinPath=$InventorBinPath"
    $addinIntermediate = $addinIntermediateDirectory.Replace('\', '/') + '/'

    dotnet restore $project $msbuildProperty `
        "-p:BaseIntermediateOutputPath=$addinIntermediate" `
        "-p:MSBuildProjectExtensionsPath=$addinIntermediate"
    if ($LASTEXITCODE -ne 0) { throw "Add-in restore failed ($LASTEXITCODE)." }

    $payloadOutput = $payloadDirectory.Replace('\', '/') + '/'
    dotnet build $project -c $Configuration --no-restore $msbuildProperty "-p:ProductVersion=$ProductVersion" `
        "-p:BaseIntermediateOutputPath=$addinIntermediate" `
        "-p:MSBuildProjectExtensionsPath=$addinIntermediate" `
        "-p:OutputPath=$payloadOutput"
    if ($LASTEXITCODE -ne 0) { throw "Add-in build failed ($LASTEXITCODE)." }

    $addInAssembly = Join-Path $payloadDirectory 'InventorDxfExporter.dll'
    $closedXml = Join-Path $payloadDirectory 'ClosedXML.dll'
    if (-not (Test-Path $addInAssembly)) { throw "Add-in assembly was not produced: $addInAssembly" }
    if (-not (Test-Path $closedXml)) { throw "ClosedXML.dll was not produced: $closedXml" }
    foreach ($ruleName in @('Doi_K_Factor_Assembly.vb')) {
        $rulePath = Join-Path $payloadDirectory $ruleName
        if (-not (Test-Path $rulePath)) { throw "Required iLogic rule was not included in the add-in payload: $rulePath" }
    }
    Copy-Item (Join-Path $scriptRoot 'InventorDxfExporter.addin') -Destination $payloadDirectory
    Copy-Item (Join-Path $scriptRoot 'Installer\Guide.txt') -Destination (Join-Path $payloadDirectory 'Guide.txt')

    $componentXml = [System.Text.StringBuilder]::new()
    [void]$componentXml.AppendLine('<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs"><Fragment><ComponentGroup Id="AddinFiles">')
    $componentIndex = 0
    foreach ($file in Get-ChildItem -LiteralPath $payloadDirectory -File |
        Where-Object { $_.Extension -ne '.pdb' -and $_.Name -notin @('InventorDxfExporter.addin', 'Guide.txt') } |
        Sort-Object Name) {
        $identity = [System.Text.Encoding]::UTF8.GetBytes("PiDiDii.DXFExporter:v3:$($file.Name)")
        $sha256 = [System.Security.Cryptography.SHA256]::Create()
        try { $guidBytes = $sha256.ComputeHash($identity)[0..15] }
        finally { $sha256.Dispose() }
        $guidBytes[7] = [byte](($guidBytes[7] -band 0x0F) -bor 0x50)
        $guidBytes[8] = [byte](($guidBytes[8] -band 0x3F) -bor 0x80)
        $componentGuid = ([guid]::new([byte[]]$guidBytes)).ToString('B').ToUpperInvariant()
        $componentKeyPath = 'Payload_' + $componentGuid.Trim('{}').Replace('-', '')
        $source = [System.Security.SecurityElement]::Escape($file.FullName)
        [void]$componentXml.AppendLine("<Component Id=`"PayloadComponent$componentIndex`" Guid=`"$componentGuid`" Directory=`"INSTALLFOLDER`">")
        [void]$componentXml.AppendLine("<RegistryValue Root=`"HKCU`" Key=`"Software\PiDiDii\InventorDxfExporter`" Name=`"$componentKeyPath`" Type=`"integer`" Value=`"1`" KeyPath=`"yes`" />")
        [void]$componentXml.AppendLine("<File Id=`"PayloadFile$componentIndex`" Source=`"$source`" /></Component>")
        $componentIndex++
    }
    [void]$componentXml.AppendLine('</ComponentGroup></Fragment></Wix>')
    [System.IO.File]::WriteAllText($payloadWxs, $componentXml.ToString(), [System.Text.Encoding]::UTF8)

    $wixIntermediate = $wixIntermediateDirectory.Replace('\', '/') + '/'
    $wixOutput = $wixOutputDirectory.Replace('\', '/') + '/'
    dotnet build $wixProject -c Release `
        "-p:PayloadDir=$payloadDirectory" `
        "-p:PayloadWxs=$payloadWxs" `
        "-p:ProductVersion=$ProductVersion" `
        '-p:Platform=x64' `
        "-p:BaseIntermediateOutputPath=$wixIntermediate" `
        "-p:MSBuildProjectExtensionsPath=$wixIntermediate" `
        "-p:OutputPath=$wixOutput"
    if ($LASTEXITCODE -ne 0) { throw "MSI build failed ($LASTEXITCODE)." }

    $builtPackage = Join-Path $wixOutputDirectory 'InventorDxfExporter-Setup.msi'
    if (-not (Test-Path $builtPackage)) { throw "MSI output was not produced: $builtPackage" }
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
    try {
        Copy-Item $builtPackage -Destination $installPackage -Force -ErrorAction Stop
    }
    catch {
        $fallbackFileName = "InventorDxfExporter-Setup-$ProductVersion-$([guid]::NewGuid().ToString('N').Substring(0, 8)).msi"
        $installPackage = Join-Path $OutputDirectory $fallbackFileName
        Copy-Item $builtPackage -Destination $installPackage -ErrorAction Stop
        Write-Warning "The default MSI path could not be overwritten. The new package was saved as: $installPackage"
    }

    Write-Host "MSI package created: $installPackage"
    Write-Host 'Close Inventor before installing or upgrading the add-in.'
    Write-Host "Install with: msiexec.exe /i `"$installPackage`""
}
finally {
    if (Test-Path -LiteralPath $stagingRoot) {
        Remove-Item -LiteralPath $stagingRoot -Recurse -Force
    }
}
