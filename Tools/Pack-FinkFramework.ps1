#requires -Version 5.1
<#
.SYNOPSIS
    导出 Fink Framework 的 .unitypackage、Git UPM 目录和离线 .tgz。
.PARAMETER PushUpm
    在本地打包完成后，将 upm-<版本> 标签推送到指定 Git 远端。
.PARAMETER PushOnly
    仅推送已生成的 Build/FinkFramework-<版本>/UPM（或 -OutputDirectory 指定目录）中的 upm-<版本> 标签。
.PARAMETER UpmOnly
    仅导出纯 UPM 目录（默认 Build/upm-<版本>），不启动 Unity、不生成 .unitypackage/.tgz、不执行 Git 操作。
.PARAMETER PackageOnly
    仅导出传统 .unitypackage（默认 Build/unitypackage-<版本>），不生成 UPM/.tgz、不执行 Git 操作。
.PARAMETER Interactive
    显示交互式菜单，手动选择运行模式（双击 Tools/Pack-FinkFramework.bat 时默认启用）。
.PARAMETER UnityEditorPath
    可指定 Unity.exe。默认查找 Unity Hub 中与工程版本一致的 Editor。
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Pack-FinkFramework.ps1 -UpmOnly
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Pack-FinkFramework.ps1 -PackageOnly
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Pack-FinkFramework.ps1
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Pack-FinkFramework.ps1 -PushUpm
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Pack-FinkFramework.ps1 -PushOnly
#>
[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [string]$UnityEditorPath,
    [switch]$UpmOnly,
    [switch]$PackageOnly,
    [switch]$PushUpm,
    [switch]$PushOnly,
    [switch]$Interactive,
    [string]$Remote = 'origin'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent

function Resolve-PackFullPath {
    param([Parameter(Mandatory)][string]$Path, [Parameter(Mandatory)][string]$BasePath)

    $combined = if ([IO.Path]::IsPathRooted($Path)) { $Path } else { Join-Path $BasePath $Path }
    $full = [IO.Path]::GetFullPath($combined)
    $root = [IO.Path]::GetPathRoot($full)
    if ($full.Length -gt $root.Length) {
        $full = $full.TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    }
    return $full
}

function Invoke-PackGit {
    param([Parameter(Mandatory)][string]$Directory, [Parameter(Mandatory)][string[]]$GitArguments)

    & git -C $Directory @GitArguments
    if ($LASTEXITCODE -ne 0) {
        throw "Git $($GitArguments[0]) 失败，退出码 $LASTEXITCODE。"
    }
}

function Get-PackRemotePushUrl {
    param([Parameter(Mandatory)][string]$Directory, [Parameter(Mandatory)][string]$RemoteName)

    $result = Invoke-PackGit -Directory $Directory -GitArguments @('remote', 'get-url', '--push', $RemoteName)
    $url = (@($result) | Where-Object { $_ } | Select-Object -First 1)
    if (!$url) {
        throw "无法获取远端 $RemoteName 的推送地址。"
    }
    return ([string]$url).Trim()
}

function Assert-RemoteTagAbsent {
    param(
        [Parameter(Mandatory)][string]$Directory,
        [Parameter(Mandatory)][string]$RemoteUrl,
        [Parameter(Mandatory)][string]$RemoteName,
        [Parameter(Mandatory)][string]$Tag,
        [Parameter(Mandatory)][string]$TagRef
    )

    $null = & git -C $Directory ls-remote --exit-code --refs $RemoteUrl $TagRef
    if ($LASTEXITCODE -eq 0) { throw "远端已存在 $Tag，已停止推送。" }
    if ($LASTEXITCODE -ne 2) { throw "无法确认远端 $RemoteName 是否已有 $Tag。" }
}

function Confirm-PushAction {
    param([Parameter(Mandatory)][string]$ActionDescription, [Parameter(Mandatory)][string]$Tag, [Parameter(Mandatory)][string]$RemoteUrl)

    while ($true) {
        $answer = (Read-Host "确认${ActionDescription}（标签 $Tag -> $RemoteUrl）？[Y/N]").Trim()
        if ($answer -match '^[Yy]$') { return $true }
        if ($answer -match '^[Nn]$') { return $false }
        Write-Host '请输入 Y 或 N。' -ForegroundColor Yellow
    }
}

function Select-PackMode {
    param(
        [Parameter(Mandatory)][string]$Version,
        [Parameter(Mandatory)][string]$Tag,
        [Parameter(Mandatory)][string]$UpmOnlyTargetPath,
        [Parameter(Mandatory)][string]$PackageOnlyTargetPath,
        [Parameter(Mandatory)][string]$TargetPath,
        [Parameter(Mandatory)][string]$RemoteName,
        [string]$RemoteDisplay
    )

    $upmOnlyStatus = if (Test-Path -LiteralPath $UpmOnlyTargetPath) { '已存在' } else { '尚未生成' }
    $packageOnlyStatus = if (Test-Path -LiteralPath $PackageOnlyTargetPath) { '已存在' } else { '尚未生成' }
    $targetStatus = if (Test-Path -LiteralPath $TargetPath) { '已存在' } else { '尚未生成' }
    $upmGitExists = Test-Path -LiteralPath (Join-Path $TargetPath 'UPM/.git') -PathType Container
    $upmStatus = if ($upmGitExists) { '已检测到本地 UPM 仓库' } else { '未检测到本地 UPM 仓库' }

    Write-Host '========================================' -ForegroundColor Cyan
    Write-Host "  Fink Framework 打包工具 (v$Version)" -ForegroundColor Cyan
    Write-Host '========================================' -ForegroundColor Cyan
    Write-Host "纯 UPM 目录：$UpmOnlyTargetPath ($upmOnlyStatus)"
    Write-Host "纯 unitypackage 目录：$PackageOnlyTargetPath ($packageOnlyStatus)"
    Write-Host "完整打包目录：$TargetPath ($targetStatus)"
    Write-Host "远端 ($RemoteName)：$RemoteDisplay"
    Write-Host "UPM 标签：$Tag ($upmStatus)"
    Write-Host ''
    Write-Host '请选择运行模式：'
    Write-Host '  [1] 仅导出 UPM 目录（不含 .unitypackage / .tgz，不做 Git 操作）'
    Write-Host '  [2] 仅打包 unitypackage（通过 Unity 导出，不含 UPM / .tgz，不做 Git 操作）'
    Write-Host '  [3] 完整双渠道打包（.unitypackage + .tgz + 带本地标签的 UPM 目录）'
    Write-Host '  [4] 完整打包并推送 UPM 标签（输出目录尚未生成时使用）'
    Write-Host '  [5] 仅推送已有 UPM 标签（已运行过模式 3 时使用）'
    Write-Host '  [0] 退出'
    Write-Host ''

    while ($true) {
        $choice = (Read-Host '请输入选项 [1/2/3/4/5/0]').Trim()
        switch ($choice) {
            '1' { return 'upm-only' }
            '2' { return 'package-only' }
            '3' { return 'pack' }
            '4' { return 'pack-push' }
            '5' { return 'push-only' }
            '0' { return 'exit' }
            'q' { return 'exit' }
            'Q' { return 'exit' }
            default { Write-Host '无效选项，请输入 1、2、3、4、5 或 0。' -ForegroundColor Yellow }
        }
    }
}

function Export-UpmPackage {
    param(
        [Parameter(Mandatory)][string]$RepositoryRoot,
        [Parameter(Mandatory)][string]$OutputPath,
        [Parameter(Mandatory)][string]$Version
    )

    $source = Join-Path $RepositoryRoot 'Assets/FinkFramework'
    $uniTask = Get-Content -LiteralPath "$source/Plugins/UniTask/package.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $target = Resolve-PackFullPath -Path $OutputPath -BasePath $PWD.Path
    if (Test-Path -LiteralPath $target) { throw "输出目录已存在，请指定新目录：$target" }

    $assetsDir = Resolve-PackFullPath -Path (Join-Path $RepositoryRoot 'Assets') -BasePath $RepositoryRoot
    if ($target.Equals($assetsDir, [StringComparison]::OrdinalIgnoreCase) -or
        $target.StartsWith($assetsDir + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw '请将包输出到 Assets 以外，避免重复导入。'
    }

    # 读取工作区源码，保留原始 GUID。内置 UniTask 仅去掉嵌套的包清单。
    $files = & git -C $source -c core.quotepath=false ls-files --cached --others --exclude-standard -- Editor Editor.meta Runtime Runtime.meta Plugins Plugins.meta
    if ($LASTEXITCODE -ne 0) { throw '无法获取框架文件清单。' }
    $files = @($files | Where-Object {
        $_ -notmatch '^Plugins/Newtonsoft\.Json(/|\.meta$)' -and
        $_ -notmatch '^Plugins/UniTask/package\.json(\.meta)?$'
    })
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
        version = $Version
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
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $manifestJson = ($manifest | ConvertTo-Json) -replace "`r`n", "`n"
    [IO.File]::WriteAllText((Join-Path $target 'package.json'), "$manifestJson`n", $utf8NoBom)

    Copy-Item -LiteralPath "$RepositoryRoot/README.md", "$RepositoryRoot/CHANGELOG.md" -Destination $target
    Copy-Item -LiteralPath "$RepositoryRoot/LICENSE" -Destination "$target/LICENSE.md"
    if (Test-Path -LiteralPath "$RepositoryRoot/Documentation" -PathType Container) {
        Copy-Item -LiteralPath "$RepositoryRoot/Documentation" -Destination $target -Recurse
    }
    $mit = (Get-Content -LiteralPath "$RepositoryRoot/LICENSE" -Raw -Encoding UTF8) -replace "`r`n", "`n"
    $notices = @"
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
"@
    $notices = ($notices -replace "`r`n", "`n")
    [IO.File]::WriteAllText((Join-Path $target 'Third Party Notices.md'), "$notices`n", $utf8NoBom)
    Write-Host "已生成 $target（建议标签 upm-$Version）。$($manifest.description)"
}

function Find-PackUnityEditor {
    param([string]$EditorVersion, [string]$OverridePath)

    if ($OverridePath) {
        return (Get-Item -LiteralPath $OverridePath).FullName
    }

    $hubConfig = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'UnityHub/editors-v2.json'
    if (Test-Path -LiteralPath $hubConfig -PathType Leaf) {
        $installations = (Get-Content -LiteralPath $hubConfig -Raw -Encoding UTF8 | ConvertFrom-Json).data
        foreach ($installation in $installations) {
            if ($installation.version -ne $EditorVersion) { continue }
            foreach ($location in $installation.location) {
                if (Test-Path -LiteralPath $location -PathType Leaf) {
                    return (Get-Item -LiteralPath $location).FullName
                }
            }
        }
    }

    $default = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) "Unity/Hub/Editor/$EditorVersion/Editor/Unity.exe"
    if (Test-Path -LiteralPath $default -PathType Leaf) { return $default }
    throw "找不到 Unity $EditorVersion。请使用 -UnityEditorPath 指定 Unity.exe。"
}

function Export-TraditionalPackage {
    param(
        [string]$Editor,
        [string]$TemporaryProject,
        [string]$PackageFile,
        [string]$LogFile
    )

    $arguments = @(
        '-batchmode', '-nographics', '-quit',
        '-projectPath', ('"' + $TemporaryProject + '"'),
        '-logFile', ('"' + $LogFile + '"'),
        '-exportPackage', 'Assets/FinkFramework', ('"' + $PackageFile + '"')
    )
    $process = Start-Process -FilePath $Editor -ArgumentList $arguments -PassThru -WindowStyle Hidden
    if (!$process.WaitForExit(600000)) {
        Stop-Process -InputObject $process -ErrorAction Stop
        $process.WaitForExit()
        throw 'Unity 批处理导出超过 10 分钟。'
    }

    if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $PackageFile -PathType Leaf) -or
        (Get-Item -LiteralPath $PackageFile).Length -eq 0) {
        if (Test-Path -LiteralPath $LogFile) { Get-Content -LiteralPath $LogFile -Tail 45 -Encoding UTF8 | Write-Host }
        throw "Unity 未成功导出 .unitypackage，退出码 $($process.ExitCode)。"
    }
}

$originalOutputEncoding = [Console]::OutputEncoding
$originalInputEncoding = [Console]::InputEncoding
try {
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [Console]::OutputEncoding = $utf8NoBom
    [Console]::InputEncoding = $utf8NoBom

    $modeCount = @($UpmOnly, $PackageOnly, $PushUpm, $PushOnly | Where-Object { $_ }).Count
    if ($modeCount -gt 1) {
        throw '-UpmOnly、-PackageOnly、-PushUpm 与 -PushOnly 不能同时使用。'
    }

    $versionSource = Get-Content -LiteralPath "$repo/Assets/FinkFramework/Runtime/Environments/EnvironmentState.cs" -Raw -Encoding UTF8
    if ($versionSource -notmatch 'public const string FrameworkVersion\s*=\s*"(\d+\.\d+\.\d+)"') {
        throw '找不到符合 x.y.z 格式的 FrameworkVersion。'
    }
    $version = $Matches[1]
    $tag = "upm-$version"
    $tagRef = "refs/tags/$tag"

    $upmOnlyOutput = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $repo "Build/upm-$version" }
    $packageOnlyOutput = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $repo "Build/unitypackage-$version" }
    $packOutput = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $repo "Build/FinkFramework-$version" }
    $upmOnlyTarget = Resolve-PackFullPath -Path $upmOnlyOutput -BasePath $PWD.Path
    $packageOnlyTarget = Resolve-PackFullPath -Path $packageOnlyOutput -BasePath $PWD.Path
    $target = Resolve-PackFullPath -Path $packOutput -BasePath $PWD.Path

    if ($Interactive -and !$UpmOnly -and !$PackageOnly -and !$PushUpm -and !$PushOnly) {
        $remoteDisplay = "(无法读取远端 $Remote)"
        try {
            $remoteDisplay = Get-PackRemotePushUrl -Directory $repo -RemoteName $Remote
        } catch { }

        $mode = Select-PackMode -Version $version -Tag $tag -UpmOnlyTargetPath $upmOnlyTarget -PackageOnlyTargetPath $packageOnlyTarget -TargetPath $target -RemoteName $Remote -RemoteDisplay $remoteDisplay
        Write-Host ''
        switch ($mode) {
            'upm-only' { $UpmOnly = $true }
            'package-only' { $PackageOnly = $true }
            'pack' { }
            'pack-push' { $PushUpm = $true }
            'push-only' { $PushOnly = $true }
            'exit' {
                Write-Host '已取消操作。'
                return
            }
        }
    }

    if ($UpmOnly) {
        Export-UpmPackage -RepositoryRoot $repo -OutputPath $upmOnlyTarget -Version $version
        return
    }

    if ($PushOnly) {
        $upm = Join-Path $target 'UPM'
        if (!(Test-Path -LiteralPath $upm -PathType Container)) {
            throw "找不到已生成的 UPM 目录：$upm。请先执行完整双渠道打包（模式 3）。"
        }
        if (!(Test-Path -LiteralPath (Join-Path $upm '.git') -PathType Container)) {
            throw "目录 $upm 不是有效的 Git 仓库，请先执行完整双渠道打包（模式 3）。"
        }
        $null = & git -C $upm rev-parse --verify --quiet $tagRef
        if ($LASTEXITCODE -ne 0) {
            throw "在 $upm 中找不到本地标签 $tag。"
        }

        $remoteUrl = Get-PackRemotePushUrl -Directory $repo -RemoteName $Remote
        Assert-RemoteTagAbsent -Directory $repo -RemoteUrl $remoteUrl -RemoteName $Remote -Tag $tag -TagRef $tagRef

        if ($Interactive -and !(Confirm-PushAction -ActionDescription '推送已有 UPM 标签' -Tag $tag -RemoteUrl $remoteUrl)) {
            Write-Host '已取消推送。'
            return
        }

        Invoke-PackGit -Directory $upm -GitArguments @('push', $remoteUrl, ($tagRef + ':' + $tagRef))
        Write-Host "已将 $tag 推送到 $Remote（$remoteUrl）。" -ForegroundColor Green
        return
    }

    $activeTarget = if ($PackageOnly) { $packageOnlyTarget } else { $target }
    $projectVersion = Get-Content -LiteralPath "$repo/ProjectSettings/ProjectVersion.txt" -Raw -Encoding UTF8
    if ($projectVersion -notmatch '(?m)^m_EditorVersion:\s*(\S+)') { throw '找不到工程的 Unity 版本。' }
    $editor = Find-PackUnityEditor -EditorVersion $Matches[1] -OverridePath $UnityEditorPath

    if (Test-Path -LiteralPath $activeTarget) { throw "输出目录已存在，请指定新目录：$activeTarget" }
    foreach ($unityFolder in 'Assets', 'Packages', 'ProjectSettings', 'Library', '.git') {
        $reserved = Resolve-PackFullPath -Path (Join-Path $repo $unityFolder) -BasePath $repo
        if ($activeTarget.Equals($reserved, [StringComparison]::OrdinalIgnoreCase) -or
            $activeTarget.StartsWith($reserved + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw "输出目录不能位于工程的 $unityFolder 目录内。"
        }
    }

    if ($PushUpm) {
        $remoteUrl = Get-PackRemotePushUrl -Directory $repo -RemoteName $Remote
        Assert-RemoteTagAbsent -Directory $repo -RemoteUrl $remoteUrl -RemoteName $Remote -Tag $tag -TagRef $tagRef

        if ($Interactive -and !(Confirm-PushAction -ActionDescription '打包完成后推送 UPM 标签' -Tag $tag -RemoteUrl $remoteUrl)) {
            Write-Host '已取消打包与推送。'
            return
        }
    }

    $sourceDescription = $null
    if (!$PackageOnly) {
        $sourceCommit = Invoke-PackGit -Directory $repo -GitArguments @('rev-parse', 'HEAD')
        $sourceChanges = Invoke-PackGit -Directory $repo -GitArguments @('status', '--porcelain', '--',
            'Assets/FinkFramework', 'Assets/FinkFramework.meta', 'README.md', 'CHANGELOG.md', 'LICENSE',
            'Documentation', 'Tools', 'Packages', 'ProjectSettings/ProjectVersion.txt')
        $sourceDescription = "Source checkout: $sourceCommit"
        if ($sourceChanges) { $sourceDescription += ' (includes uncommitted packaging inputs)' }
    }

    $parent = [IO.Directory]::GetParent($activeTarget).FullName
    [IO.Directory]::CreateDirectory($parent) | Out-Null
    $resolvedParent = (Resolve-Path -LiteralPath $parent).Path
    $staging = Join-Path $resolvedParent ('.fink-pack-' + [Guid]::NewGuid().ToString('N'))
    $artifacts = Join-Path $staging 'Artifacts'
    $upm = Join-Path $artifacts 'UPM'
    $temporaryProject = Join-Path $staging 'ExportProject'
    [IO.Directory]::CreateDirectory($artifacts) | Out-Null

    try {
        if (!$PackageOnly) {
            Export-UpmPackage -RepositoryRoot $repo -OutputPath $upm -Version $version
            $manifest = Get-Content -LiteralPath "$upm/package.json" -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($manifest.version -ne $version) { throw 'UPM 包版本与框架版本不一致。' }

            # 离线包和 Git 标签来自同一个打包提交。
            Invoke-PackGit -Directory $upm -GitArguments @('init', '--quiet')
            Invoke-PackGit -Directory $upm -GitArguments @('-c', 'core.autocrlf=false', 'add', '--force', '--', '.')
            Invoke-PackGit -Directory $upm -GitArguments @('-c', 'user.name=Fink Framework Packager',
                '-c', 'user.email=packager@fink-framework.invalid', 'commit', '--quiet',
                '-m', "Package Fink Framework $version", '-m', $sourceDescription)
            Invoke-PackGit -Directory $upm -GitArguments @('tag', $tag)
            $tarball = Join-Path $artifacts "FinkFramework-$version.tgz"
            Invoke-PackGit -Directory $upm -GitArguments @('archive', '--format=tar.gz', '--prefix=package/',
                "--output=$tarball", $tag)
        }

        $assetFiles = Invoke-PackGit -Directory $repo -GitArguments @('-c', 'core.quotepath=false',
            'ls-files', '--cached', '--others', '--exclude-standard', '--', 'Assets/FinkFramework', 'Assets/FinkFramework.meta')
        foreach ($file in $assetFiles) {
            $destination = Join-Path $temporaryProject $file
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
            [IO.File]::Copy((Join-Path $repo $file), $destination)
        }
        foreach ($file in 'Packages/manifest.json', 'Packages/packages-lock.json', 'ProjectSettings/ProjectVersion.txt') {
            $destination = Join-Path $temporaryProject $file
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null
            [IO.File]::Copy((Join-Path $repo $file), $destination)
        }

        $traditional = Join-Path $artifacts "FinkFramework-$version.unitypackage"
        Write-Host '正在通过 Unity 批处理导出传统安装包…'
        $exportOptions = @{
            Editor = $editor
            TemporaryProject = $temporaryProject
            PackageFile = $traditional
            LogFile = Join-Path $staging 'UnityExport.log'
        }
        Export-TraditionalPackage @exportOptions

        [IO.Directory]::Move($artifacts, $activeTarget)
    }
    finally {
        # 仅清理本次创建的临时目录。
        if (Test-Path -LiteralPath $staging) {
            $resolvedStaging = (Resolve-Path -LiteralPath $staging).Path
            if ($resolvedStaging -ine $staging -or (Split-Path $resolvedStaging -Parent) -ine $resolvedParent -or
                ((Get-Item -LiteralPath $resolvedStaging -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw "临时目录路径异常，已停止清理：$resolvedStaging"
            }
            Remove-Item -LiteralPath $resolvedStaging -Recurse -Force
        }
    }

    if ($PackageOnly) {
        Write-Host "导出完成：$activeTarget" -ForegroundColor Green
        Write-Host "  FinkFramework-$version.unitypackage"
        return
    }

    Write-Host "打包完成：$activeTarget" -ForegroundColor Green
    Write-Host "  FinkFramework-$version.unitypackage"
    Write-Host "  FinkFramework-$version.tgz"
    Write-Host "  UPM（Git 标签 $tag）"
    if ($PushUpm) {
        Invoke-PackGit -Directory (Join-Path $activeTarget 'UPM') -GitArguments @('push', $remoteUrl, ($tagRef + ':' + $tagRef))
        Write-Host "已将 $tag 推送到 $Remote（$remoteUrl）。" -ForegroundColor Green
    }
}
catch {
    if ($Interactive) {
        Write-Host ''
        Write-Host "错误：$($_.Exception.Message)" -ForegroundColor Red
        exit 1
    }
    throw
}
finally {
    [Console]::OutputEncoding = $originalOutputEncoding
    [Console]::InputEncoding = $originalInputEncoding
}
