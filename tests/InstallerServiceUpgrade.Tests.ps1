# How install.ps1 stops, installs and checks the service (WI-160 TEST-080 to TEST-086). Invoke-DevCraftCli is replaced by a
# recorder, so no real service, Run value or user Path is touched.
$ErrorActionPreference = "Stop"

$env:DEVCRAFT_INSTALLER_TEST_MODE = "1"
. (Join-Path (Split-Path -Parent $PSScriptRoot) "install.ps1")
$realCli = (Get-Command Invoke-DevCraftCli -ErrorAction SilentlyContinue).ScriptBlock

function Assert-Equal($Expected, $Actual, $Description) {
    if ($Expected -ne $Actual) {
        throw "$Description expected '$Expected' but got '$Actual'"
    }
}

function Assert-True($Value, $Description) {
    if (-not $Value) {
        throw $Description
    }
}

$calls = New-Object System.Collections.ArrayList
$exitCodes = @{}

function Use-Recorder {
    function script:Invoke-DevCraftCli($Path, $Arguments) {
        $which = if ((Split-Path -Parent $Path) -eq $InstallDir) { "installed" } else { "package" }
        $calls.Add("$which $($Arguments -join ' ')") | Out-Null
        if ($Arguments[1] -eq "prepare-upgrade") {
            $script:profileSeen = Get-Content -Raw (Join-Path $InstallDir "README.md")
        }

        $code = if ($exitCodes.ContainsKey($Arguments[1])) { $exitCodes[$Arguments[1]] } else { 0 }
        return [PSCustomObject]@{ ExitCode = $code; Output = "$($Arguments[1]) says PID 62409" }
    }

    function script:Add-ToPath {
        $calls.Add("path") | Out-Null
    }
}

function New-Sandbox {
    $root = Join-Path ([System.IO.Path]::GetTempPath()) "devcraft installer upgrade $([Guid]::NewGuid())"
    $script:InstallDir = Join-Path $root "install"
    $script:package = Join-Path $root "package"
    New-Item -ItemType Directory -Force -Path $InstallDir, (Join-Path $package "profile") | Out-Null
    Set-Content (Join-Path $InstallDir "README.md") "old profile"
    Set-Content (Join-Path $InstallDir "devcraft.exe") "old cli"
    Set-Content (Join-Path $InstallDir "devcraft-service.exe") "old service"
    Set-Content (Join-Path (Join-Path $package "profile") "README.md") "new profile"
    Set-Content (Join-Path $package "devcraft.exe") "new cli"
    Set-Content (Join-Path $package "devcraft-service.exe") "new service"
    $calls.Clear()
    $exitCodes.Clear()
    $script:ServiceFailure = $null
    $env:DEVCRAFT_NO_SERVICE = $null
    Use-Recorder
    function script:Install-FromRelease { Install-FromDirectory $package }
}

function Get-FolderHash {
    return (Get-ChildItem -LiteralPath $InstallDir -Recurse -File -Force | Sort-Object FullName |
        ForEach-Object { "$($_.FullName) $((Get-FileHash -LiteralPath $_.FullName).Hash)" }) -join "`n"
}

# Runs the block and returns what it printed and the message it failed with (null when it did not).
function Invoke-Captured($Block) {
    $script:thrown = $null
    $script:printed = & {
        try {
            & $Block
        }
        catch {
            $script:thrown = $_.Exception.Message
        }
    } *>&1 | Out-String
}

function Test-PrepareUsesPackageCli {
    New-Sandbox
    Remove-Item (Join-Path $InstallDir "devcraft.exe")
    Invoke-Captured { Install-FromDirectory $package }

    Assert-Equal $null $thrown "install without an installed CLI"
    Assert-Equal "package service prepare-upgrade --install-dir $InstallDir" $calls[0] "first call"
    Assert-True ($profileSeen -like "old profile*") "prepare runs before the profile copy"
    Assert-True ((Get-Content -Raw (Join-Path $InstallDir "README.md")) -like "new profile*") "the profile is copied"
}

function Test-FailedPrepareChangesNothing {
    New-Sandbox
    $exitCodes["prepare-upgrade"] = 1
    $before = Get-FolderHash
    Invoke-Captured { Install-FromDirectory $package }

    Assert-True $thrown "a failed prepare must throw"
    Assert-True ($printed -like "*62409*") "the PID is shown: $printed"
    Assert-True ($thrown -like "*devcraft service start*") "it says how to start the service: $thrown"
    Assert-Equal $before (Get-FolderHash) "install folder"
}

function Test-SuccessCallsInOrder {
    New-Sandbox
    Invoke-Captured { Main }

    Assert-Equal $null $thrown "a successful upgrade"
    $expected = "package service prepare-upgrade --install-dir $InstallDir;installed service install;installed service verify --install-dir $InstallDir;path"
    Assert-Equal $expected ($calls -join ";") "calls"
    Assert-True ($printed -like "*installed and running*") "success is shown"
}

function Test-FailedServiceFailsAfterPath {
    foreach ($step in @("install", "verify")) {
        New-Sandbox
        $exitCodes[$step] = 1
        Invoke-Captured { Main }

        Assert-True $thrown "a failed service $step must throw"
        Assert-Equal 1 @($calls | Where-Object { $_ -eq "path" }).Count "Add-ToPath after a failed $step"
        Assert-True ($printed -like "*$step says*") "the output of $step is shown"
        Assert-True ($printed -notlike "*installed and running*") "no success after a failed $step"
    }
}

function Test-NoServicePreparesOnly {
    New-Sandbox
    $env:DEVCRAFT_NO_SERVICE = "0"
    Invoke-Captured { Install-FromDirectory $package }
    $env:DEVCRAFT_NO_SERVICE = $null

    Assert-Equal $null $thrown "DEVCRAFT_NO_SERVICE"
    Assert-Equal "package service prepare-upgrade --install-dir $InstallDir" ($calls -join ";") "calls"
    Assert-True ($printed -like "*devcraft service start*") "it says how to start the service"
}

function Test-OlderPackage {
    New-Sandbox
    $exitCodes["prepare-upgrade"] = 2
    $exitCodes["install"] = 1
    Invoke-Captured { Main }

    Assert-Equal $null $thrown "an older package keeps its result"
    $expected = "package service prepare-upgrade --install-dir $InstallDir;installed service stop;installed service install;path"
    Assert-Equal $expected ($calls -join ";") "calls"
    Assert-True ($printed -notlike "*prepare-upgrade says*") "the usage text is hidden"
    Assert-True ($printed -like "*could not be started*") "the old warning is shown"
}

function Test-Version1PackageGetsNoServiceCall {
    New-Sandbox
    Remove-Item (Join-Path $package "devcraft-service.exe")
    Invoke-Captured { Install-FromDirectory $package }

    Assert-Equal $null $thrown "a Version 1 package"
    Assert-Equal "installed service stop" ($calls -join ";") "calls"
}

function Test-CliThatWritesToStderr {
    Assert-True $realCli "Invoke-DevCraftCli exists"
    $env:DEVCRAFT_APPCONFIG = "elsewhere.json"
    try {
        $result = if ($env:OS -eq "Windows_NT") {
            & $realCli (Join-Path $env:SystemRoot "System32\cmd.exe") @("/c", "echo [%DEVCRAFT_APPCONFIG%]& echo oops 1>&2& exit 3")
        } else {
            & $realCli "/bin/sh" @("-c", 'echo "[$DEVCRAFT_APPCONFIG]"; echo oops >&2; exit 3')
        }

        Assert-Equal "elsewhere.json" $env:DEVCRAFT_APPCONFIG "DEVCRAFT_APPCONFIG afterwards"
    }
    finally {
        $env:DEVCRAFT_APPCONFIG = $null
    }

    Assert-Equal 3 $result.ExitCode "exit code"
    Assert-True ($result.Output -like "*oops*") "stderr is captured: $($result.Output)"
    Assert-True ($result.Output -notlike "*elsewhere*") "the CLI does not see DEVCRAFT_APPCONFIG: $($result.Output)"
    Assert-True ($result.Output -notlike "*CategoryInfo*") "stderr is plain text: $($result.Output)"
}

function Test-CliThatCannotStartChangesNothing {
    Assert-True $realCli "Invoke-DevCraftCli exists"
    New-Sandbox
    # The package's devcraft.exe is a text file.
    Set-Item function:script:Invoke-DevCraftCli $realCli
    $before = Get-FolderHash
    Invoke-Captured { Install-FromDirectory $package }

    Assert-True ($thrown -like "*TEMP*") "it names the TEMP folder: $thrown"
    Assert-Equal $before (Get-FolderHash) "install folder"
}

$failures = @()
$tests = @(
    "Test-PrepareUsesPackageCli",
    "Test-FailedPrepareChangesNothing",
    "Test-SuccessCallsInOrder",
    "Test-FailedServiceFailsAfterPath",
    "Test-NoServicePreparesOnly",
    "Test-OlderPackage",
    "Test-Version1PackageGetsNoServiceCall",
    "Test-CliThatWritesToStderr",
    "Test-CliThatCannotStartChangesNothing"
)

foreach ($test in $tests) {
    try {
        & $test
        Write-Host "passed: $test"
    }
    catch {
        $failures += "$test - $($_.Exception.Message)"
        Write-Host "FAILED: $test - $($_.Exception.Message)"
    }
}

if ($failures.Count -gt 0) {
    throw "InstallerServiceUpgrade.Tests.ps1 failed: $($failures.Count) of $($tests.Count)"
}

Write-Host "InstallerServiceUpgrade.Tests.ps1 passed"
