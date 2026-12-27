#requires -Version 7.0
<#
    pwsh -File Tools/Export-Upm.ps1 [-OutputDirectory <新目录>]
    仅生成本地包。发布时将输出目录作为 Git 根目录，标签为 upm-<版本>。
    不修改源工程、不提交、不推送。
#>
[CmdletBinding()]
param([string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$source = Join-Path $repo 'Assets/FinkFramework'
$state = Get-Content -LiteralPath "$source/Runtime/Environments/EnvironmentState.cs" -Raw
if ($state -notmatch 'public const string FrameworkVersion\s*=\s*"(\d+\.\d+\.\d+)"') {
    throw '找不到 FrameworkVersion 或版本号不符合 x.y.z 格式。'
}
$version = $Matches[1]
$uniTask = Get-Content -LiteralPath "$source/Plugins/UniTask/package.json" -Raw | ConvertFrom-Json
if (!$OutputDirectory) { $OutputDirectory = Join-Path $repo "Build/upm-$version" }
$target = [IO.Path]::GetFullPath($OutputDirectory, $PWD.Path)
if (Test-Path -LiteralPath $target) { throw "输出目录已存在，请指定新目录：$target" }
if ($target.StartsWith((Join-Path $repo 'Assets/'), [StringComparison]::OrdinalIgnoreCase)) {
    throw '请将包输出到 Assets 以外，避免重复导入。'
}

# 读取工作区源码，保留原始 GUID。内置 UniTask 仅去掉嵌套的包清单。
$files = git -C $source -c core.quotepath=false ls-files --cached --others --exclude-standard -- Editor Editor.meta Runtime Runtime.meta Plugins Plugins.meta
if ($LASTEXITCODE -ne 0) { throw '无法获取框架文件清单。' }
$files = $files | Where-Object {
    $_ -notmatch '^Plugins/Newtonsoft\.Json(/|\.meta$)' -and
    $_ -notmatch '^Plugins/UniTask/package\.json(\.meta)?$'
}
foreach ($required in 'Editor/FinkFramework.Editor.asmdef', 'Runtime/FinkFramework.Runtime.asmdef',
    'Plugins/UniTask/Runtime/UniTask.asmdef', 'Plugins/UniTask/Editor/UniTaskTrackerTreeView.cs') {
    if ($required -notin $files) { throw "缺少 $required" }
}
foreach ($file in $files) {
    if ($file -notlike '*.meta' -and "$file.meta" -notin $files) { throw "缺少 $file.meta" }
    $dest = Join-Path $target $file
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest)) | Out-Null
    [IO.File]::Copy((Join-Path $source $file), $dest)
}

$manifest = [ordered]@{
    name = 'com.finkkk.finkframework'
    displayName = 'Fink Framework'
    version = $version
    unity = '2022.3'
    description = "已内置 UniTask $($uniTask.version)，请勿重复安装。请勿同时导入 Fink Framework 的 .unitypackage。"
    license = 'MIT'
    documentationUrl = 'https://www.finkkk.cn/fink-framework'
    dependencies = [ordered]@{
        'com.unity.ugui' = '1.0.0'
        'com.unity.textmeshpro' = '3.0.9'
        'com.unity.nuget.newtonsoft-json' = '3.2.1'
    }
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath "$target/package.json" -Encoding utf8
Copy-Item -LiteralPath "$repo/README.md", "$repo/CHANGELOG.md" -Destination $target
Copy-Item -LiteralPath "$repo/LICENSE" -Destination "$target/LICENSE.md"
if (Test-Path -LiteralPath "$repo/Documentation~" -PathType Container) {
    Copy-Item -LiteralPath "$repo/Documentation~" -Destination $target -Recurse
}
$mit = Get-Content -LiteralPath "$repo/LICENSE" -Raw
@"
# Third Party Notices

UniTask $($uniTask.version) (includes local Unity Editor compatibility fixes)
https://github.com/Cysharp/UniTask
Copyright (c) 2019 Yoshifumi Kawai / Cysharp, Inc.

ExcelDataReader
https://github.com/ExcelDataReader/ExcelDataReader
Copyright (c) 2014 ExcelDataReader

$($mit.Substring($mit.IndexOf('Permission is hereby granted')))

Odin Serializer
https://github.com/TeamSirenix/odin-serializer
See Plugins/Odin/OdinSerializer/LICENSE.
"@ | Set-Content -LiteralPath "$target/Third Party Notices.md" -Encoding utf8
Write-Host "已生成 $target（建议标签 upm-$version）。$($manifest.description)"
