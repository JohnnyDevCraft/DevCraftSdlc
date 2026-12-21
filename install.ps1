$ErrorActionPreference = "Stop"

$Repository = if ($env:DEVCRAFT_REPOSITORY) { $env:DEVCRAFT_REPOSITORY } else { "JohnnyDevCraft/DevCraftSdlc" }
$InstallDir = if ($env:DEVCRAFT_HOME) { $env:DEVCRAFT_HOME } else { Join-Path $HOME ".DevCraft" }

# Set when the files were installed but the service does not run; Main reports it after the PATH step.
$ServiceFailure = $null

function Fail($Message) {
    throw "DevCraft install failed: $Message"
}

function Resolve-Rid($Readings) {
    foreach ($reading in $Readings) {
        $name = "$reading".Trim().ToUpperInvariant()

        if ($name -eq "AMD64" -or $name -eq "X64") {
            return "win-x64"
        }

        if ($name -eq "ARM64") {
            return "win-arm64"
        }
    }

    return $null
}

function Get-Rid {
    # A 32-bit shell on 64-bit Windows reports the real processor in PROCESSOR_ARCHITEW6432.
    $readings = @($env:PROCESSOR_ARCHITEW6432, $env:PROCESSOR_ARCHITECTURE)

    try {
        $readings += [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture
    }
    catch {
        # Older .NET Framework builds do not have RuntimeInformation.
        $readings += "unavailable"
    }

    $rid = Resolve-Rid $readings

    if (-not $rid) {
        Fail "unsupported CPU architecture (PROCESSOR_ARCHITEW6432='$($readings[0])', PROCESSOR_ARCHITECTURE='$($readings[1])', OSArchitecture='$($readings[2])')"
    }

    return $rid
}

function Get-ProfileRelativePath($SourceRoot, $FullName) {
    return $FullName.Substring($SourceRoot.Length).TrimStart("\", "/")
}

function Copy-Profile($SourceProfile) {
    New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null

    if (Test-Path -LiteralPath $SourceProfile) {
        $sourceRoot = (Get-Item -LiteralPath $SourceProfile).FullName

        Get-ChildItem -LiteralPath $sourceRoot -Directory -Recurse | ForEach-Object {
            $relativePath = Get-ProfileRelativePath $sourceRoot $_.FullName
            New-Item -ItemType Directory -Force -Path (Join-Path $InstallDir $relativePath) | Out-Null
        }

        Get-ChildItem -LiteralPath $sourceRoot -File -Recurse | Where-Object { $_.Name -ne "soul.md" } | ForEach-Object {
            $relativePath = Get-ProfileRelativePath $sourceRoot $_.FullName
            $targetPath = Join-Path $InstallDir $relativePath
            # Seeded user data: copy only when missing so reinstalls never reset it.
            $isSeededUserData = @("configure.json", "features/projects.json") -contains $relativePath.Replace("\", "/")
            if (-not ($isSeededUserData -and (Test-Path -LiteralPath $targetPath))) {
                New-Item -ItemType Directory -Force -Path (Split-Path -Parent $targetPath) | Out-Null
                Copy-Item -LiteralPath $_.FullName -Destination $targetPath -Force
            }
        }
    }

    @(
        "architectures",
        "feature-storage",
        "features",
        "project-types",
        "skills",
        "standards",
        "templates"
    ) | ForEach-Object {
        New-Item -ItemType Directory -Force -Path (Join-Path $InstallDir $_) | Out-Null
    }
}

function Remove-OldBinaries($TargetDirectory, $TargetName) {
    # A binary that was still running during an earlier install could not be deleted then.
    Get-ChildItem -LiteralPath $TargetDirectory -Filter ".$TargetName.*.old" -Force | ForEach-Object {
        Remove-OldBinary $_.FullName
    }
}

function Remove-OldBinary($Path) {
    try {
        Remove-Item -LiteralPath $Path -Force -ErrorAction Stop
    }
    catch {
        # Still running; the next install removes it.
    }
}

function Install-Binary($SourceBinary, $TargetBinary) {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $TargetBinary) | Out-Null
    # .NET file calls resolve relative paths against the process folder, not the PowerShell location.
    $targetDirectory = (Get-Item -LiteralPath (Split-Path -Parent $TargetBinary)).FullName
    $targetName = Split-Path -Leaf $TargetBinary
    $TargetBinary = Join-Path $targetDirectory $targetName
    $tempBinary = Join-Path $targetDirectory ".devcraft-install-$([Guid]::NewGuid()).tmp"
    $oldBinary = $null

    Remove-OldBinaries $targetDirectory $targetName

    try {
        Copy-Item -LiteralPath $SourceBinary -Destination $tempBinary -Force

        # Moving onto an existing devcraft.exe fails with "file already exists" when it cannot be
        # deleted, such as while it runs. Windows still allows renaming it, so move it aside first.
        if (Test-Path -LiteralPath $TargetBinary) {
            $oldBinary = Join-Path $targetDirectory ".$targetName.$([Guid]::NewGuid()).old"
            [System.IO.File]::Move($TargetBinary, $oldBinary)
        }

        try {
            [System.IO.File]::Move($tempBinary, $TargetBinary)
        }
        catch {
            if ($oldBinary) {
                [System.IO.File]::Move($oldBinary, $TargetBinary)
                $oldBinary = $null
            }

            throw
        }
    }
    finally {
        if (Test-Path -LiteralPath $tempBinary) {
            Remove-Item -LiteralPath $tempBinary -Force
        }
    }

    if ($oldBinary) {
        Remove-OldBinary $oldBinary
    }
}

# Runs a DevCraft CLI and returns its exit code and output; ExitCode is $null when it could not be started.
# DEVCRAFT_APPCONFIG is cleared, so the CLI uses the settings the registered service will use.
function Invoke-DevCraftCli($Path, $Arguments) {
    # Windows PowerShell 5.1 turns redirected native stderr into terminating errors under "Stop".
    $ErrorActionPreference = "Continue"
    $savedAppConfig = $env:DEVCRAFT_APPCONFIG
    $env:DEVCRAFT_APPCONFIG = $null
    $global:LASTEXITCODE = $null

    try {
        $output = (& $Path @Arguments 2>&1 | ForEach-Object { "$_" }) -join [Environment]::NewLine
        return [PSCustomObject]@{ ExitCode = $global:LASTEXITCODE; Output = $output }
    }
    catch {
        return [PSCustomObject]@{ ExitCode = $null; Output = $_.Exception.Message }
    }
    finally {
        $env:DEVCRAFT_APPCONFIG = $savedAppConfig
    }
}

function Get-InstallDirArgument {
    # Windows PowerShell 5.1 would pass a backslash before the closing quote as an escaped quote.
    return $InstallDir.TrimEnd("\", "/")
}

# Stops the service and every leftover service process of this install folder before a file is changed. The CLI of the
# package does it, because the installed one may be missing, broken or too old to know about leftovers. Returns $false
# when the package is older than this step; then the installed CLI is asked, as before.
function Invoke-PrepareUpgrade($PackageDir) {
    # Without devcraft-service.exe this is a Version 1 package, whose CLI would open its interactive menu.
    if (Test-Path -LiteralPath (Join-Path $PackageDir "devcraft-service.exe")) {
        Write-Host "Stopping the DevCraft service..."
        $result = Invoke-DevCraftCli (Join-Path $PackageDir "devcraft.exe") @("service", "prepare-upgrade", "--install-dir", (Get-InstallDirArgument))

        if ($result.ExitCode -ne 2) {
            Write-Host $result.Output
        }

        if ($null -eq $result.ExitCode) {
            Fail "the new DevCraft CLI could not run from $PackageDir, so nothing was changed. Set TEMP to a folder that allows programs to run, and try again."
        }

        if ($result.ExitCode -eq 0) {
            return $true
        }

        if ($result.ExitCode -ne 2) {
            Fail "the DevCraft service could not be stopped, so no file was changed. The service may be stopped now; to start it again, run: devcraft service start"
        }
    }

    # Only a Version 2 install (one that has devcraft-service.exe) is asked, for the same reason as above.
    $installedCli = Join-Path $InstallDir "devcraft.exe"
    if ((Test-Path (Join-Path $InstallDir "devcraft-service.exe")) -and (Test-Path $installedCli)) {
        Invoke-DevCraftCli $installedCli @("service", "stop") | Out-Null
    }

    return $false
}

# Registers and starts the service, then waits until the new version answers. Returns why it does not run, or $null.
function Start-DevCraftService($InstalledCli) {
    $result = Invoke-DevCraftCli $InstalledCli @("service", "install")
    Write-Host $result.Output
    if ($result.ExitCode -ne 0) {
        return "the files are installed, but the DevCraft service could not be started. After fixing the cause, run: devcraft service install"
    }

    $result = Invoke-DevCraftCli $InstalledCli @("service", "verify", "--install-dir", (Get-InstallDirArgument))
    if ($result.ExitCode -ne 0) {
        Write-Host $result.Output
        return "the files are installed, but the new DevCraft service does not answer"
    }

    Write-Host "DevCraft service installed and running."
    return $null
}

function Start-OlderService($InstalledCli) {
    $result = Invoke-DevCraftCli $InstalledCli @("service", "install")
    if ($result.Output) {
        Write-Host $result.Output
    }

    if ($result.ExitCode -eq 0) {
        Write-Host "DevCraft service installed and running."
    } else {
        Write-Warning "The DevCraft service could not be started. Run: devcraft service install"
    }
}

function Install-FromDirectory($PackageDir) {
    $binary = Join-Path $PackageDir "devcraft.exe"

    if (-not (Test-Path $binary)) {
        Fail "package binary not found"
    }

    $prepared = Invoke-PrepareUpgrade $PackageDir
    $installedCli = Join-Path $InstallDir "devcraft.exe"

    Copy-Profile (Join-Path $PackageDir "profile")
    Install-Binary $binary $installedCli

    # Version 2 service. AppConfig.json and soul.md in the install folder are never overwritten. The service is
    # registered to start at sign-in and started (set DEVCRAFT_NO_SERVICE=1 to skip). The desktop app is installed
    # separately and needs it running.
    $serviceBinary = Join-Path $PackageDir "devcraft-service.exe"
    if (-not (Test-Path $serviceBinary)) {
        return
    }

    Install-Binary $serviceBinary (Join-Path $InstallDir "devcraft-service.exe")
    if ($env:DEVCRAFT_NO_SERVICE) {
        if ($prepared) {
            Write-Host "The DevCraft service is stopped (DEVCRAFT_NO_SERVICE is set). To start it, run: devcraft service start (or devcraft service install the first time)."
        }
    } elseif ($prepared) {
        $script:ServiceFailure = Start-DevCraftService $installedCli
    } else {
        Start-OlderService $installedCli
    }
}

function Get-NormalizedVersionTag($Version) {
    if ($Version.StartsWith("v")) {
        return $Version
    }

    return "v$Version"
}

function Get-VersionParts($Tag) {
    $normalized = Get-NormalizedVersionTag $Tag
    $value = $normalized.Substring(1)
    $pieces = $value -split "-", 2
    $core = $pieces[0] -split "\."
    $preLabel = ""
    $preNumber = 0
    $preRank = 9

    if ($pieces.Count -gt 1) {
        $prePieces = $pieces[1] -split "\.", 2
        $preLabel = $prePieces[0]

        if ($prePieces.Count -gt 1 -and [int]::TryParse($prePieces[1], [ref]$preNumber)) {
            $preNumber = [int]$prePieces[1]
        }

        $preRank = switch ($preLabel) {
            "alpha" { 1 }
            "beta" { 2 }
            "rc" { 3 }
            default { 0 }
        }
    }

    [PSCustomObject]@{
        Major = [int]$core[0]
        Minor = [int]$core[1]
        Patch = [int]$core[2]
        PreRank = $preRank
        PreNumber = $preNumber
    }
}

function Test-VersionGreater($Left, $Right) {
    $leftParts = Get-VersionParts $Left
    $rightParts = Get-VersionParts $Right

    foreach ($part in @("Major", "Minor", "Patch", "PreRank", "PreNumber")) {
        if ($leftParts.$part -gt $rightParts.$part) {
            return $true
        }

        if ($leftParts.$part -lt $rightParts.$part) {
            return $false
        }
    }

    return $false
}

# Picks the newest release tag. With an asset name, only releases that carry that asset count, so a release published
# without its archives (its build failed) is skipped in favor of the newest one that has them.
function Select-ReleaseTag($Releases, $AssetName) {
    if ($env:DEVCRAFT_VERSION) {
        return Get-NormalizedVersionTag $env:DEVCRAFT_VERSION
    }

    $selected = $null

    foreach ($release in $Releases) {
        if ($release.draft) {
            continue
        }

        if ($AssetName -and -not (@($release.assets) | Where-Object { $_.name -eq $AssetName })) {
            continue
        }

        if ($release.tag_name -notmatch '^v\d+\.\d+\.\d+(-[A-Za-z]+\.\d+)?$') {
            continue
        }

        if (-not $selected -or (Test-VersionGreater $release.tag_name $selected)) {
            $selected = $release.tag_name
        }
    }

    if (-not $selected) {
        if ($AssetName) {
            Fail "no published DevCraft release has $AssetName"
        }

        Fail "no published DevCraft release found"
    }

    return $selected
}

# Calls the GitHub API. A GITHUB_TOKEN, when set (as in CI), is sent so the request gets the authenticated rate limit.
function Invoke-GitHubApi($Uri) {
    if ($env:GITHUB_TOKEN) {
        return Invoke-RestMethod $Uri -Headers @{ Authorization = "Bearer $env:GITHUB_TOKEN" }
    }

    return Invoke-RestMethod $Uri
}

# Resolves the release to install: DEVCRAFT_VERSION when set, otherwise the newest release that has $AssetName.
function Get-ReleaseTag($AssetName) {
    if ($env:DEVCRAFT_VERSION) {
        return Get-NormalizedVersionTag $env:DEVCRAFT_VERSION
    }

    $releases = @(Invoke-GitHubApi "https://api.github.com/repos/$Repository/releases?per_page=100")

    # GitHub's release list can omit a release for a while (for example after its tag is re-pushed); the latest
    # release endpoint does not, so its tag is a candidate too. It is 404 when every release is a prerelease.
    try {
        $releases += Invoke-GitHubApi "https://api.github.com/repos/$Repository/releases/latest"
    } catch {
    }

    return Select-ReleaseTag $releases $AssetName
}

function Get-AssetUrl($Rid, $ReleaseTag) {
    $release = Invoke-GitHubApi "https://api.github.com/repos/$Repository/releases/tags/$ReleaseTag"
    $assetName = "DevCraft-$Rid.zip"
    $asset = $release.assets | Where-Object { $_.name -eq $assetName } | Select-Object -First 1

    if (-not $asset) {
        Fail "no release asset found for $Rid in $ReleaseTag"
    }

    return $asset.browser_download_url
}

function Install-FromRelease {
    $rid = Get-Rid
    $temp = Join-Path ([System.IO.Path]::GetTempPath()) "devcraft-install-$([Guid]::NewGuid())"
    $archive = Join-Path $temp "DevCraft-$rid.zip"
    $packageDir = Join-Path $temp "package"

    New-Item -ItemType Directory -Force -Path $temp, $packageDir | Out-Null
    $releaseTag = Get-ReleaseTag "DevCraft-$rid.zip"
    $assetUrl = Get-AssetUrl $rid $releaseTag

    Write-Host "Downloading DevCraft $releaseTag for $rid..."
    Invoke-WebRequest $assetUrl -OutFile $archive -UseBasicParsing
    Expand-Archive $archive -DestinationPath $packageDir -Force
    Install-FromDirectory $packageDir
}

function Add-ToPath {
    Write-Host "DevCraft installed in $InstallDir"

    if ($env:DEVCRAFT_NO_MODIFY_PATH) {
        Write-Host "PATH was not changed. Add $InstallDir to PATH, then run: devcraft"
        return
    }

    $currentPath = [Environment]::GetEnvironmentVariable("Path", "User")
    $paths = $currentPath -split ";"

    if ($paths -notcontains $InstallDir) {
        $newPath = if ([string]::IsNullOrWhiteSpace($currentPath)) { $InstallDir } else { "$currentPath;$InstallDir" }
        [Environment]::SetEnvironmentVariable("Path", $newPath, "User")
    }

    Write-Host "Open a new PowerShell window, then run: devcraft"
}

function Test-LocalPackage($Directory) {
    # Piping the script to Invoke-Expression leaves no script folder to inspect.
    if ([string]::IsNullOrWhiteSpace($Directory)) {
        return $false
    }

    return (Test-Path (Join-Path $Directory "devcraft.exe")) -and (Test-Path (Join-Path $Directory "profile"))
}

function Main {
    if (Test-LocalPackage $PSScriptRoot) {
        Install-FromDirectory $PSScriptRoot
    } else {
        Install-FromRelease
    }

    Add-ToPath

    if ($ServiceFailure) {
        Fail $ServiceFailure
    }
}

if (-not $env:DEVCRAFT_INSTALLER_TEST_MODE) {
    Main
}
