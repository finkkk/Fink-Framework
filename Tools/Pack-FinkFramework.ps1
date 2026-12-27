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
.PARAMETER ReleaseOnly
    仅提取 CHANGELOG.md 中当前版本的更新日志并创建 GitHub Release（需安装并登录 gh，否则回退为手动提示）。
.PARAMETER DraftRelease
    搭配 -ReleaseOnly 在命令行模式下创建草稿 Release（交互模式下可现场选择 D/P/N）。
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
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Pack-FinkFramework.ps1 -ReleaseOnly
#>
[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [string]$UnityEditorPath,
    [switch]$UpmOnly,
    [switch]$PackageOnly,
    [switch]$PushUpm,
    [switch]$PushOnly,
    [switch]$ReleaseOnly,
    [switch]$DraftRelease,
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

function Get-ReadmeUpmStatus {
    param([Parameter(Mandatory)][string]$RepositoryRoot, [Parameter(Mandatory)][string]$Version)

    $readmePath = Join-Path $RepositoryRoot 'README.md'
    if (!(Test-Path -LiteralPath $readmePath -PathType Leaf)) {
        return @{ State = 'Missing'; Path = $readmePath; Versions = @() }
    }

    $pattern = '(https://github\.com/[^\s\)`"]+\.git#upm-)(\d+\.\d+\.\d+)'
    $originalBytes = [IO.File]::ReadAllBytes($readmePath)
    $content = [IO.File]::ReadAllText($readmePath, [Text.Encoding]::UTF8)
    $matches = [regex]::Matches($content, $pattern)
    if ($matches.Count -eq 0) {
        return @{ State = 'NotFound'; Path = $readmePath; Versions = @() }
    }

    $versions = @($matches | ForEach-Object { $_.Groups[2].Value } | Sort-Object -Unique)
    if ($versions.Count -eq 1 -and $versions[0] -eq $Version) {
        return @{ State = 'UpToDate'; Path = $readmePath; Versions = $versions }
    }

    $updatedContent = [regex]::Replace($content, $pattern, ('${1}' + $Version))
    return @{
        State = 'Outdated'
        Path = $readmePath
        Versions = $versions
        OriginalBytes = $originalBytes
        UpdatedContent = $updatedContent
    }
}

function Start-ReadmeUpmUpdate {
    param([Parameter(Mandatory)][string]$RepositoryRoot, [Parameter(Mandatory)][string]$Version)

    $status = Get-ReadmeUpmStatus -RepositoryRoot $RepositoryRoot -Version $Version
    switch ($status.State) {
        'Missing' {
            Write-Warning '未找到 README.md，已跳过 Git UPM 示例 URL 自动更新。'
            return $null
        }
        'NotFound' {
            Write-Warning 'README.md 中未找到 Git UPM 示例 URL（...git#upm-x.y.z），已跳过自动更新。'
            return $null
        }
        'UpToDate' {
            Write-Host "README.md 中的 Git URL 已是 upm-$Version，无需更新。"
            return $null
        }
    }

    $readmeDirty = & git -C $RepositoryRoot status --porcelain -- README.md
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "无法检查 README.md 的 Git 状态，已跳过自动更新（请手动改为 #upm-$Version）。"
        return $null
    }
    if ($readmeDirty) {
        Write-Warning "README.md 存在未提交修改，已跳过自动更新与提交（请手动将示例 URL 改为 #upm-$Version）。"
        return $null
    }

    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [IO.File]::WriteAllText($status.Path, $status.UpdatedContent, $utf8NoBom)
    Write-Host "已将 README.md 中的 Git URL 从 $($status.Versions -join ', ') 更新为 upm-$Version（将在标签推送成功后自动提交并推送）。"
    return @{
        Path = $status.Path
        OriginalBytes = $status.OriginalBytes
        Version = $Version
        Committed = $false
    }
}

function Complete-ReadmeUpmSync {
    param(
        [Parameter(Mandatory)][string]$RepositoryRoot,
        [Parameter(Mandatory)][string]$Version,
        [Parameter(Mandatory)][string]$RemoteName,
        [hashtable]$PendingUpdate
    )

    if (!$PendingUpdate) { return }
    $tag = "upm-$Version"

    $otherStaged = @(& git -C $RepositoryRoot diff --cached --name-only | Where-Object { $_ -and $_ -ne 'README.md' })
    if ($LASTEXITCODE -ne 0 -or $otherStaged.Count -gt 0) {
        Write-Warning "暂存区存在其他待提交文件，已保留本地修改但跳过 README.md 自动提交与推送，请手动提交。"
        $PendingUpdate.Committed = $true
        return
    }

    & git -C $RepositoryRoot add -- README.md
    if ($LASTEXITCODE -ne 0) {
        Write-Warning '暂存 README.md 失败，已保留本地修改，请手动提交并推送。'
        $PendingUpdate.Committed = $true
        return
    }

    & git -C $RepositoryRoot commit --only -m "docs(readme): 更新 UPM 安装示例版本至 $tag" -- README.md
    if ($LASTEXITCODE -ne 0) {
        Write-Warning '自动提交 README.md 失败，已保留本地修改，请手动提交并推送。'
        $PendingUpdate.Committed = $true
        return
    }
    $PendingUpdate.Committed = $true

    $upstream = & git -C $RepositoryRoot rev-parse --abbrev-ref --symbolic-full-name '@{u}' 2>$null
    if ($LASTEXITCODE -ne 0 -or !$upstream) {
        Write-Warning "README.md 已在本地提交，但当前分支未配置上游分支，请手动推送。"
        return
    }

    $parts = ([string]$upstream).Trim().Split('/', 2)
    if ($parts.Count -ne 2 -or $parts[0] -ne $RemoteName) {
        Write-Warning "README.md 已在本地提交，但当前分支跟踪的是 $upstream 而非 $RemoteName，请手动推送。"
        return
    }

    & git -C $RepositoryRoot push $RemoteName ("HEAD:" + $parts[1])
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "README.md 已在本地提交，但推送到 $RemoteName/$($parts[1]) 失败（退出码 $LASTEXITCODE），请手动执行 git push。"
        return
    }
    Write-Host "已将 README.md 的示例版本更新（$tag）提交并推送到 $RemoteName/$($parts[1])。" -ForegroundColor Green
}

function Restore-ReadmeIfPending {
    param([hashtable]$PendingUpdate)

    if ($PendingUpdate -and !$PendingUpdate.Committed -and $PendingUpdate.OriginalBytes) {
        try {
            [IO.File]::WriteAllBytes($PendingUpdate.Path, $PendingUpdate.OriginalBytes)
            Write-Host '已回滚 README.md 的未提交版本修改。' -ForegroundColor Yellow
        } catch {
            Write-Warning "回滚 README.md 失败，请手动检查：$_"
        }
    }
}

function Resolve-GhExecutable {
    $cmd = Get-Command gh -ErrorAction SilentlyContinue
    if ($cmd -and $cmd.Source) { return $cmd.Source }

    $defaultPath = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'GitHub CLI\gh.exe'
    if (Test-Path -LiteralPath $defaultPath -PathType Leaf) { return $defaultPath }
    return $null
}

function Get-GitHubRepoSlug {
    param([string]$RemoteUrl)

    if ($RemoteUrl -and $RemoteUrl -match 'github\.com[:/]([^/]+/[^/]+?)(?:\.git)?$') {
        return $Matches[1]
    }
    return $null
}

function Get-UpstreamBranchName {
    param([Parameter(Mandatory)][string]$RepositoryRoot, [Parameter(Mandatory)][string]$RemoteName)

    $upstream = & git -C $RepositoryRoot rev-parse --abbrev-ref --symbolic-full-name '@{u}' 2>$null
    if ($LASTEXITCODE -eq 0 -and $upstream) {
        $parts = ([string]$upstream).Trim().Split('/', 2)
        if ($parts.Count -eq 2 -and $parts[0] -eq $RemoteName) {
            return $parts[1]
        }
    }
    return 'main'
}

function Get-ChangelogReleaseEntry {
    param([Parameter(Mandatory)][string]$RepositoryRoot, [Parameter(Mandatory)][string]$Version)

    $changelogPath = Join-Path $RepositoryRoot 'CHANGELOG.md'
    if (!(Test-Path -LiteralPath $changelogPath -PathType Leaf)) {
        return @{ State = 'Missing'; Path = $changelogPath; Notes = $null }
    }

    $content = ([IO.File]::ReadAllText($changelogPath, [Text.Encoding]::UTF8)) -replace "`r`n", "`n"
    $headerPattern = "(?m)^### v$([regex]::Escape($Version))(?:\s|$).*$"
    $headerMatch = [regex]::Match($content, $headerPattern)
    if (!$headerMatch.Success) {
        return @{ State = 'NotFound'; Path = $changelogPath; Notes = $null }
    }

    $bodyStart = $headerMatch.Index + $headerMatch.Length
    $rest = $content.Substring($bodyStart)
    $endMatch = [regex]::Match($rest, '(?m)^(?:---\s*$|### v\d+\.\d+\.\d+(?:\s|$))')
    $rawBody = if ($endMatch.Success) { $rest.Substring(0, $endMatch.Index) } else { $rest }
    $body = $rawBody.Trim()
    if (!$body) {
        return @{ State = 'Empty'; Path = $changelogPath; Notes = $null }
    }

    $fullEntry = ($headerMatch.Value.TrimEnd() + "`n`n" + $body)
    return @{ State = 'Ready'; Path = $changelogPath; Notes = $fullEntry }
}

function Read-ReleaseAction {
    param([Parameter(Mandatory)][string]$Version)

    Write-Host ''
    Write-Host "是否创建 GitHub Release $Version 并上传两个安装包？" -ForegroundColor Cyan
    Write-Host '  [D] 创建草稿（推荐，浏览器确认后再点发布）'
    Write-Host '  [P] 直接正式发布'
    Write-Host '  [N] 跳过（稍后手动发布）'
    while ($true) {
        $answer = (Read-Host '请输入选项 [D/P/N]').Trim()
        switch -Regex ($answer) {
            '^[Dd]$' { return 'draft' }
            '^[Pp]$' { return 'publish' }
            '^[Nn]$' { return 'skip' }
            default { Write-Host '无效选项，请输入 D、P 或 N。' -ForegroundColor Yellow }
        }
    }
}

function Invoke-GitHubReleaseCreation {
    param(
        [Parameter(Mandatory)][string]$RepositoryRoot,
        [Parameter(Mandatory)][string]$Version,
        [Parameter(Mandatory)][string]$Tag,
        [Parameter(Mandatory)][string]$OutputPath,
        [Parameter(Mandatory)][string]$RemoteName,
        [Parameter(Mandatory)][string]$RemoteUrl,
        [switch]$Interactive,
        [switch]$DraftRelease
    )

    $unityPackageFile = Join-Path $OutputPath "FinkFramework-$Version.unitypackage"
    $tarballFile = Join-Path $OutputPath "FinkFramework-$Version.tgz"
    $missingFiles = @()
    foreach ($asset in $unityPackageFile, $tarballFile) {
        if (!(Test-Path -LiteralPath $asset -PathType Leaf) -or (Get-Item -LiteralPath $asset).Length -eq 0) {
            $missingFiles += $asset
        }
    }
    if ($missingFiles.Count -gt 0) {
        Write-Warning "缺少以下打包文件，无法自动创建 Release：`n  - $($missingFiles -join "`n  - ")"
        Show-ReleaseNextSteps -Version $Version -Tag $Tag -OutputPath $OutputPath -RemoteUrl $RemoteUrl -TagPushed
        return $false
    }

    $changelog = Get-ChangelogReleaseEntry -RepositoryRoot $RepositoryRoot -Version $Version
    switch ($changelog.State) {
        'Missing' {
            Write-Warning '未找到 CHANGELOG.md，无法自动提取更新日志，已回退为手动发布步骤。'
            Show-ReleaseNextSteps -Version $Version -Tag $Tag -OutputPath $OutputPath -RemoteUrl $RemoteUrl -TagPushed
            return $false
        }
        'NotFound' {
            Write-Warning "CHANGELOG.md 中未找到 ### v$Version 的更新日志，已跳过自动创建 Release，请补齐日志或手动发布。"
            Show-ReleaseNextSteps -Version $Version -Tag $Tag -OutputPath $OutputPath -RemoteUrl $RemoteUrl -TagPushed
            return $false
        }
        'Empty' {
            Write-Warning "CHANGELOG.md 中 v$Version 段落正文为空，格式不完整，已跳过自动创建 Release。"
            Show-ReleaseNextSteps -Version $Version -Tag $Tag -OutputPath $OutputPath -RemoteUrl $RemoteUrl -TagPushed
            return $false
        }
    }

    $gh = Resolve-GhExecutable
    if (!$gh) {
        Write-Warning '未检测到 GitHub CLI (gh)。请先执行 "winget install --id GitHub.cli" 并运行 "gh auth login"，已回退为手动发布步骤。'
        Show-ReleaseNextSteps -Version $Version -Tag $Tag -OutputPath $OutputPath -RemoteUrl $RemoteUrl -TagPushed
        return $false
    }

    & $gh auth status --hostname github.com *> $null
    if ($LASTEXITCODE -ne 0) {
        Write-Warning 'GitHub CLI (gh) 尚未登录，请先运行 "gh auth login"，已回退为手动发布步骤。'
        Show-ReleaseNextSteps -Version $Version -Tag $Tag -OutputPath $OutputPath -RemoteUrl $RemoteUrl -TagPushed
        return $false
    }

    $repoSlug = Get-GitHubRepoSlug -RemoteUrl $RemoteUrl
    if (!$repoSlug) {
        Write-Warning "远端地址不是 GitHub 仓库（$RemoteUrl），无法自动创建 Release。"
        Show-ReleaseNextSteps -Version $Version -Tag $Tag -OutputPath $OutputPath -RemoteUrl $RemoteUrl -TagPushed
        return $false
    }

    & $gh release view $Version --repo $repoSlug *> $null
    if ($LASTEXITCODE -eq 0) {
        Write-Warning "GitHub Release $Version 已存在（https://github.com/$repoSlug/releases/tag/$Version），已停止覆盖。"
        return $false
    }

    $useDraft = [bool]$DraftRelease
    if ($Interactive) {
        $action = Read-ReleaseAction -Version $Version
        if ($action -eq 'skip') {
            Write-Host '已跳过创建 GitHub Release。'
            Show-ReleaseNextSteps -Version $Version -Tag $Tag -OutputPath $OutputPath -RemoteUrl $RemoteUrl -TagPushed
            return $false
        }
        $useDraft = ($action -eq 'draft')
    }

    $targetBranch = Get-UpstreamBranchName -RepositoryRoot $RepositoryRoot -RemoteName $RemoteName
    $notesFile = Join-Path ([IO.Path]::GetTempPath()) ("fink-release-notes-$Version-" + [Guid]::NewGuid().ToString('N') + '.md')
    try {
        $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
        [IO.File]::WriteAllText($notesFile, $changelog.Notes + "`n", $utf8NoBom)

        $ghArgs = @(
            'release', 'create', $Version, $unityPackageFile, $tarballFile,
            '--repo', $repoSlug,
            '--target', $targetBranch,
            '--title', $Version,
            '--notes-file', $notesFile
        )
        if ($useDraft) { $ghArgs += '--draft' }

        Write-Host "正在创建 GitHub Release $Version（目标分支 $targetBranch）…"
        $releaseOutput = & $gh @ghArgs
        if ($LASTEXITCODE -ne 0) {
            Write-Warning "创建 GitHub Release 失败（退出码 $LASTEXITCODE），已回退为手动发布步骤。"
            Show-ReleaseNextSteps -Version $Version -Tag $Tag -OutputPath $OutputPath -RemoteUrl $RemoteUrl -TagPushed
            return $false
        }

        $releaseUrl = (@($releaseOutput) | Where-Object { $_ } | Select-Object -Last 1)
        if ($useDraft) {
            Write-Host "已创建 GitHub 草稿 Release $Version：$releaseUrl" -ForegroundColor Green
            Write-Host '请在浏览器检查内容和附件后，点击 Publish release 完成发布。' -ForegroundColor Cyan
        } else {
            Write-Host "已正式发布 GitHub Release $Version：$releaseUrl" -ForegroundColor Green
        }
        return $true
    }
    finally {
        if (Test-Path -LiteralPath $notesFile) {
            Remove-Item -LiteralPath $notesFile -Force -ErrorAction SilentlyContinue
        }
    }
}

function Show-ReleaseNextSteps {
    param(
        [Parameter(Mandatory)][string]$Version,
        [Parameter(Mandatory)][string]$Tag,
        [Parameter(Mandatory)][string]$OutputPath,
        [string]$RemoteUrl,
        [switch]$TagPushed
    )

    Write-Host ''
    Write-Host '下一步操作：' -ForegroundColor Cyan
    if (!$TagPushed) {
        Write-Host "  1. （可选）先用本地 UPM 目录或 .tgz 在测试工程验证安装"
        Write-Host "  2. 再次运行脚本并选择模式 [5] 推送 $Tag 标签（会自动同步 README.md 并可创建 Release）"
        Write-Host "  3. 或单独运行模式 [6] 创建 GitHub Release $Version"
        return
    }

    $releaseUrl = 'GitHub Releases 页面'
    $repoSlug = Get-GitHubRepoSlug -RemoteUrl $RemoteUrl
    if ($repoSlug) {
        $releaseUrl = "https://github.com/$repoSlug/releases/new"
    }
    Write-Host "  1. 打开 $releaseUrl"
    Write-Host "  2. Tag 填写 $Version（Target 选 main），Title 填写 $Version"
    Write-Host "  3. 粘贴 CHANGELOG.md 中 v$Version 的更新日志"
    Write-Host "  4. 上传以下两个文件后点击 Publish release："
    Write-Host "     - $OutputPath\FinkFramework-$Version.unitypackage"
    Write-Host "     - $OutputPath\FinkFramework-$Version.tgz"
}

function Select-PackMode {
    param(
        [Parameter(Mandatory)][string]$Version,
        [Parameter(Mandatory)][string]$Tag,
        [Parameter(Mandatory)][string]$UpmOnlyTargetPath,
        [Parameter(Mandatory)][string]$PackageOnlyTargetPath,
        [Parameter(Mandatory)][string]$TargetPath,
        [Parameter(Mandatory)][string]$RemoteName,
        [string]$RemoteDisplay,
        [hashtable]$ReadmeStatus,
        [hashtable]$ChangelogStatus,
        [bool]$GhAvailable
    )

    $upmOnlyStatus = if (Test-Path -LiteralPath $UpmOnlyTargetPath) { '已存在' } else { '尚未生成' }
    $packageOnlyStatus = if (Test-Path -LiteralPath $PackageOnlyTargetPath) { '已存在' } else { '尚未生成' }
    $targetStatus = if (Test-Path -LiteralPath $TargetPath) { '已存在' } else { '尚未生成' }
    $upmGitExists = Test-Path -LiteralPath (Join-Path $TargetPath 'UPM/.git') -PathType Container
    $upmStatus = if ($upmGitExists) { '已检测到本地 UPM 仓库' } else { '未检测到本地 UPM 仓库' }
    $readmeSummary = switch ($ReadmeStatus.State) {
        'UpToDate' { "upm-$Version (已是最新)" }
        'Outdated' { "upm-$($ReadmeStatus.Versions -join ', ') (推送时将自动更新为 $Tag)" }
        'NotFound' { '未找到示例 URL（推送时会提示警告）' }
        default { '未找到 README.md（推送时会提示警告）' }
    }
    $changelogSummary = switch ($ChangelogStatus.State) {
        'Ready' { "已检测到 v$Version（格式正常）" }
        'Empty' { "v$Version 正文为空（发 Release 时会警告跳过）" }
        'NotFound' { "未找到 v$Version（发 Release 时会警告跳过）" }
        default { '未找到 CHANGELOG.md（发 Release 时会警告跳过）' }
    }
    $ghSummary = if ($GhAvailable) { '已安装' } else { '未安装（发 Release 时将回退为手动步骤）' }

    Write-Host '========================================' -ForegroundColor Cyan
    Write-Host "  Fink Framework 打包工具 (v$Version)" -ForegroundColor Cyan
    Write-Host '========================================' -ForegroundColor Cyan
    Write-Host '发版前请确认：EnvironmentState.FrameworkVersion 已更新、CHANGELOG.md 已补齐更新日志、代码改动已提交推送。' -ForegroundColor Yellow
    Write-Host ''
    Write-Host "纯 UPM 目录：$UpmOnlyTargetPath ($upmOnlyStatus)"
    Write-Host "纯 unitypackage 目录：$PackageOnlyTargetPath ($packageOnlyStatus)"
    Write-Host "完整打包目录：$TargetPath ($targetStatus)"
    Write-Host "远端 ($RemoteName)：$RemoteDisplay"
    Write-Host "UPM 标签：$Tag ($upmStatus)"
    Write-Host "README 示例标签：$readmeSummary"
    Write-Host "CHANGELOG 状态：$changelogSummary"
    Write-Host "GitHub CLI (gh)：$ghSummary"
    Write-Host ''
    Write-Host '请选择运行模式：'
    Write-Host '  [1] 仅导出 UPM 目录（不含 .unitypackage / .tgz，不做 Git 操作）'
    Write-Host '  [2] 仅打包 unitypackage（通过 Unity 导出，不含 UPM / .tgz，不做 Git 操作）'
    Write-Host '  [3] 完整双渠道打包（.unitypackage + .tgz + 带本地标签的 UPM 目录）'
    Write-Host '  [4] 完整打包并推送 UPM 标签（推送后同步 README，并可选创建 Release）'
    Write-Host '  [5] 仅推送已有 UPM 标签（推送后同步 README，并可选创建 Release）'
    Write-Host '  [6] 仅创建 GitHub Release（自动提取更新日志并上传两个安装包）'
    Write-Host '  [0] 退出'
    Write-Host ''

    while ($true) {
        $choice = (Read-Host '请输入选项 [1/2/3/4/5/6/0]').Trim()
        switch ($choice) {
            '1' { return 'upm-only' }
            '2' { return 'package-only' }
            '3' { return 'pack' }
            '4' { return 'pack-push' }
            '5' { return 'push-only' }
            '6' { return 'release-only' }
            '0' { return 'exit' }
            'q' { return 'exit' }
            'Q' { return 'exit' }
            default { Write-Host '无效选项，请输入 1、2、3、4、5、6 或 0。' -ForegroundColor Yellow }
        }
    }
}

function New-DeterministicMetaGuid {
    param([Parameter(Mandatory)][string]$RelativePath)

    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes("com.finkkk.finkframework:$RelativePath")
        $hash = $sha.ComputeHash($bytes)
        return (-join ($hash[0..15] | ForEach-Object { $_.ToString('x2') }))
    }
    finally {
        $sha.Dispose()
    }
}

function Write-TextScriptMeta {
    param(
        [Parameter(Mandatory)][string]$FilePath,
        [Parameter(Mandatory)][string]$RelativePath
    )

    $guid = New-DeterministicMetaGuid -RelativePath $RelativePath
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $metaContent = "fileFormatVersion: 2`nguid: $guid`nTextScriptImporter:`n  externalObjects: {}`n  userData: `n  assetBundleName: `n  assetBundleVariant: `n"
    [IO.File]::WriteAllText("$FilePath.meta", $metaContent, $utf8NoBom)
}

function Assert-UpmMetaFilesComplete {
    param([Parameter(Mandatory)][string]$PackageRoot)

    $missing = New-Object System.Collections.Generic.List[string]
    $queue = New-Object System.Collections.Generic.Queue[string]
    $queue.Enqueue($PackageRoot)
    while ($queue.Count -gt 0) {
        $dir = $queue.Dequeue()
        foreach ($item in Get-ChildItem -LiteralPath $dir -Force) {
            if ($item.Name.StartsWith('.') -or $item.Name.EndsWith('~') -or $item.Extension -eq '.meta') {
                continue
            }
            if (!(Test-Path -LiteralPath ($item.FullName + '.meta') -PathType Leaf)) {
                $missing.Add($item.FullName.Substring($PackageRoot.Length).TrimStart('\', '/'))
            }
            if ($item.PSIsContainer) {
                $queue.Enqueue($item.FullName)
            }
        }
    }
    if ($missing.Count -gt 0) {
        throw "UPM 包中以下条目缺少 .meta 文件（会导致 Unity PackageCache 报错）：`n  - $($missing -join "`n  - ")"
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

    # UPM 包内使用 Documentation~（带 ~ 后缀）避免 Unity 报错或把 README 截图当作纹理导入，并同步调整包内 README 图片路径。
    $readmeText = ([IO.File]::ReadAllText((Join-Path $RepositoryRoot 'README.md'), [Text.Encoding]::UTF8)) -replace 'Documentation/Images/', 'Documentation~/Images/'
    [IO.File]::WriteAllText((Join-Path $target 'README.md'), $readmeText, $utf8NoBom)
    Copy-Item -LiteralPath "$RepositoryRoot/CHANGELOG.md" -Destination "$target/CHANGELOG.md"
    Copy-Item -LiteralPath "$RepositoryRoot/LICENSE" -Destination "$target/LICENSE.md"
    if (Test-Path -LiteralPath "$RepositoryRoot/Documentation" -PathType Container) {
        Copy-Item -LiteralPath "$RepositoryRoot/Documentation" -Destination (Join-Path $target 'Documentation~') -Recurse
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

    # 为 UPM 根目录所有非隐藏文本文件生成固定 GUID 的 .meta，防止 PackageCache 报错。
    foreach ($rootFile in 'package.json', 'README.md', 'CHANGELOG.md', 'LICENSE.md', 'Third Party Notices.md') {
        Write-TextScriptMeta -FilePath (Join-Path $target $rootFile) -RelativePath $rootFile
    }
    Assert-UpmMetaFilesComplete -PackageRoot $target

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
$pendingReadmeUpdate = $null
try {
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [Console]::OutputEncoding = $utf8NoBom
    [Console]::InputEncoding = $utf8NoBom

    $modeCount = @($UpmOnly, $PackageOnly, $PushUpm, $PushOnly, $ReleaseOnly | Where-Object { $_ }).Count
    if ($modeCount -gt 1) {
        throw '-UpmOnly、-PackageOnly、-PushUpm、-PushOnly 与 -ReleaseOnly 不能同时使用。'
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

    if ($Interactive -and !$UpmOnly -and !$PackageOnly -and !$PushUpm -and !$PushOnly -and !$ReleaseOnly) {
        $remoteDisplay = "(无法读取远端 $Remote)"
        try {
            $remoteDisplay = Get-PackRemotePushUrl -Directory $repo -RemoteName $Remote
        } catch { }

        $readmeStatus = Get-ReadmeUpmStatus -RepositoryRoot $repo -Version $version
        $changelogStatus = Get-ChangelogReleaseEntry -RepositoryRoot $repo -Version $version
        $ghAvailable = [bool](Resolve-GhExecutable)
        $mode = Select-PackMode -Version $version -Tag $tag -UpmOnlyTargetPath $upmOnlyTarget -PackageOnlyTargetPath $packageOnlyTarget -TargetPath $target -RemoteName $Remote -RemoteDisplay $remoteDisplay -ReadmeStatus $readmeStatus -ChangelogStatus $changelogStatus -GhAvailable $ghAvailable
        Write-Host ''
        switch ($mode) {
            'upm-only' { $UpmOnly = $true }
            'package-only' { $PackageOnly = $true }
            'pack' { }
            'pack-push' { $PushUpm = $true }
            'push-only' { $PushOnly = $true }
            'release-only' { $ReleaseOnly = $true }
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

    if ($ReleaseOnly) {
        $remoteUrl = Get-PackRemotePushUrl -Directory $repo -RemoteName $Remote
        [void](Invoke-GitHubReleaseCreation -RepositoryRoot $repo -Version $version -Tag $tag -OutputPath $target -RemoteName $Remote -RemoteUrl $remoteUrl -Interactive:$Interactive -DraftRelease:$DraftRelease)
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

        $pendingReadmeUpdate = Start-ReadmeUpmUpdate -RepositoryRoot $repo -Version $version
        Complete-ReadmeUpmSync -RepositoryRoot $repo -Version $version -RemoteName $Remote -PendingUpdate $pendingReadmeUpdate
        if ($Interactive) {
            [void](Invoke-GitHubReleaseCreation -RepositoryRoot $repo -Version $version -Tag $tag -OutputPath $target -RemoteName $Remote -RemoteUrl $remoteUrl -Interactive -DraftRelease:$DraftRelease)
        } else {
            Show-ReleaseNextSteps -Version $version -Tag $tag -OutputPath $target -RemoteUrl $remoteUrl -TagPushed
        }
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

        # 先更新 README.md，确保打包产物内的 README.md 也包含新版本标签；标签推送成功后再提交推送。
        $pendingReadmeUpdate = Start-ReadmeUpmUpdate -RepositoryRoot $repo -Version $version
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

        Complete-ReadmeUpmSync -RepositoryRoot $repo -Version $version -RemoteName $Remote -PendingUpdate $pendingReadmeUpdate
        if ($Interactive) {
            [void](Invoke-GitHubReleaseCreation -RepositoryRoot $repo -Version $version -Tag $tag -OutputPath $activeTarget -RemoteName $Remote -RemoteUrl $remoteUrl -Interactive -DraftRelease:$DraftRelease)
        } else {
            Show-ReleaseNextSteps -Version $version -Tag $tag -OutputPath $activeTarget -RemoteUrl $remoteUrl -TagPushed
        }
    } else {
        Show-ReleaseNextSteps -Version $version -Tag $tag -OutputPath $activeTarget
    }
}
catch {
    Restore-ReadmeIfPending -PendingUpdate $pendingReadmeUpdate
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
