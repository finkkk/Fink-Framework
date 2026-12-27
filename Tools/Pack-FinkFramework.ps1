#requires -Version 7.0
<#
.SYNOPSIS
    导出 Fink Framework 的 .unitypackage、Git UPM 目录和离线 .tgz。
.PARAMETER PushUpm
    在本地打包完成后，将 upm-<版本> 标签推送到指定 Git 远端。
.PARAMETER UnityEditorPath
    可指定 Unity.exe。默认查找 Unity Hub 中与工程版本一致的 Editor。
.EXAMPLE
    pwsh -File Tools/Pack-FinkFramework.ps1
.EXAMPLE
    pwsh -File Tools/Pack-FinkFramework.ps1 -PushUpm
#>
[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [string]$UnityEditorPath,
    [switch]$PushUpm,
    [string]$Remote = 'origin'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent

function Invoke-PackGit {
    param([Parameter(Mandatory)][string]$Directory, [Parameter(Mandatory)][string[]]$GitArguments)

    & git -C $Directory @GitArguments
    if ($LASTEXITCODE -ne 0) {
        throw "Git $($GitArguments[0]) 失败，退出码 $LASTEXITCODE。"
    }
}

function Find-PackUnityEditor {
    param([string]$EditorVersion, [string]$OverridePath)

    if ($OverridePath) {
        return (Get-Item -LiteralPath $OverridePath).FullName
    }

    $hubConfig = Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'UnityHub/editors-v2.json'
    if (Test-Path -LiteralPath $hubConfig -PathType Leaf) {
        $installations = (Get-Content -LiteralPath $hubConfig -Raw | ConvertFrom-Json).data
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
        if (Test-Path -LiteralPath $LogFile) { Get-Content -LiteralPath $LogFile -Tail 45 | Write-Host }
        throw "Unity 未成功导出 .unitypackage，退出码 $($process.ExitCode)。"
    }
}

$versionSource = Get-Content -LiteralPath "$repo/Assets/FinkFramework/Runtime/Environments/EnvironmentState.cs" -Raw
if ($versionSource -notmatch 'public const string FrameworkVersion\s*=\s*"(\d+\.\d+\.\d+)"') {
    throw '找不到符合 x.y.z 格式的 FrameworkVersion。'
}
$version = $Matches[1]
$tag = "upm-$version"
$tagRef = "refs/tags/$tag"
$projectVersion = Get-Content -LiteralPath "$repo/ProjectSettings/ProjectVersion.txt" -Raw
if ($projectVersion -notmatch '(?m)^m_EditorVersion:\s*(\S+)') { throw '找不到工程的 Unity 版本。' }
$editor = Find-PackUnityEditor -EditorVersion $Matches[1] -OverridePath $UnityEditorPath

if (!$OutputDirectory) { $OutputDirectory = Join-Path $repo "Build/FinkFramework-$version" }
$target = [IO.Path]::GetFullPath($OutputDirectory, $PWD.Path)
if (Test-Path -LiteralPath $target) { throw "输出目录已存在，请指定新目录：$target" }
foreach ($unityFolder in 'Assets', 'Packages', 'ProjectSettings', 'Library', '.git') {
    $reserved = Join-Path $repo $unityFolder
    if ($target.Equals($reserved, [StringComparison]::OrdinalIgnoreCase) -or
        $target.StartsWith($reserved + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "输出目录不能位于工程的 $unityFolder 目录内。"
    }
}

if ($PushUpm) {
    $remoteUrl = Invoke-PackGit -Directory $repo -GitArguments @('remote', 'get-url', '--push', $Remote)
    $null = & git -C $repo ls-remote --exit-code --refs $remoteUrl $tagRef
    if ($LASTEXITCODE -eq 0) { throw "远端已存在 $tag，已停止发布。" }
    if ($LASTEXITCODE -ne 2) { throw "无法确认远端 $Remote 是否已有 $tag。" }
}

$sourceCommit = Invoke-PackGit -Directory $repo -GitArguments @('rev-parse', 'HEAD')
$sourceChanges = Invoke-PackGit -Directory $repo -GitArguments @('status', '--porcelain', '--',
    'Assets/FinkFramework', 'Assets/FinkFramework.meta', 'README.md', 'CHANGELOG.md', 'LICENSE',
    'Documentation~', 'Tools', 'Packages', 'ProjectSettings/ProjectVersion.txt')
$sourceDescription = "Source checkout: $sourceCommit"
if ($sourceChanges) { $sourceDescription += ' (includes uncommitted packaging inputs)' }

$parent = [IO.Directory]::GetParent($target).FullName
[IO.Directory]::CreateDirectory($parent) | Out-Null
$resolvedParent = (Resolve-Path -LiteralPath $parent).Path
$staging = Join-Path $resolvedParent ('.fink-pack-' + [Guid]::NewGuid().ToString('N'))
$artifacts = Join-Path $staging 'Artifacts'
$upm = Join-Path $artifacts 'UPM'
$temporaryProject = Join-Path $staging 'ExportProject'
[IO.Directory]::CreateDirectory($artifacts) | Out-Null

try {
    & "$PSScriptRoot/Export-Upm.ps1" -OutputDirectory $upm
    $manifest = Get-Content -LiteralPath "$upm/package.json" -Raw | ConvertFrom-Json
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

    [IO.Directory]::Move($artifacts, $target)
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

Write-Host "打包完成：$target"
Write-Host "  FinkFramework-$version.unitypackage"
Write-Host "  FinkFramework-$version.tgz"
Write-Host "  UPM（Git 标签 $tag）"
if ($PushUpm) {
    Invoke-PackGit -Directory (Join-Path $target 'UPM') -GitArguments @('push', $remoteUrl, ($tagRef + ':' + $tagRef))
    Write-Host "已将 $tag 推送到 $Remote。"
}
