#Requires -Version 7.0
<#
.SYNOPSIS
    Validates, builds, tests, packages, and optionally publishes Vital Surgery releases for SPT 4.1.x or SPT 5.0.x.
.DESCRIPTION
    Supports local Forge-compliant packaging (-PackageOnly) and verified GitHub Release publishing:
    1. Selects target track via -Target (Spt50 default, or Spt41).
    2. Verifies SemVer, Forge Mod::GUID_REGEX, PluginInfo.cs, VitalSurgery.Spt41.csproj (Spt41) / Directory.Build.props (Spt50), README.md, and CHANGELOG.md version parity.
    3. Runs Release build and unit tests (unless -SkipTests is passed), stamping matching PE metadata for the selected track.
    4. Verifies compiled DLL PE metadata (AssemblyVersion, FileVersion, ProductVersion) for the plugin DLL and VitalSurgery.Core.dll.
    5. Creates and re-verifies an ordinally sorted deterministic POSIX-path VitalSurgery-<Version>.zip archive.
    6. When not -PackageOnly, verifies clean git state and publishes/updates the GitHub Release via gh CLI.
#>
param(
    [ValidateSet("Spt41", "Spt50")]
    [string]$Target = "Spt50",
    [switch]$PackageOnly,
    [switch]$SkipTests,
    [switch]$Overwrite,
    [string]$TagName,
    [string]$OutputDir
)

$ErrorActionPreference = "Stop"

$repoRoot = $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($repoRoot)) {
    $repoRoot = (Get-Location).ProviderPath
}

$isSpt41 = ($Target -eq "Spt41")
$pluginProjectName = if ($isSpt41) { "VitalSurgery.Spt41" } else { "VitalSurgery.Spt50" }
$pluginTfm = if ($isSpt41) { "netstandard2.1" } else { "net10.0" }
$pluginDllName = "$pluginProjectName.dll"

$propsPath = [System.IO.Path]::Combine($repoRoot, "Directory.Build.props")
$pluginProjectPath = [System.IO.Path]::Combine($repoRoot, "src", $pluginProjectName, "$pluginProjectName.csproj")
$pluginInfoPath = [System.IO.Path]::Combine($repoRoot, "src", $pluginProjectName, "PluginInfo.cs")
$testProjectPath = [System.IO.Path]::Combine($repoRoot, "tests", "VitalSurgery.Core.Tests", "VitalSurgery.Core.Tests.csproj")
$readmePath = [System.IO.Path]::Combine($repoRoot, "README.md")
$changelogPath = [System.IO.Path]::Combine($repoRoot, "CHANGELOG.md")
$licensePath = [System.IO.Path]::Combine($repoRoot, "LICENSE")
$bugReportTemplatePath = [System.IO.Path]::Combine($repoRoot, ".github", "ISSUE_TEMPLATE", "bug_report.yml")
$buildOutDir = [System.IO.Path]::Combine($repoRoot, "src", $pluginProjectName, "bin", "Release", $pluginTfm)

$semverPattern = '^(\d+\.\d+\.\d+)$'
$forgeGuidPattern = '^[a-z0-9-]+(\.[a-z0-9-]+)*$'

foreach ($requiredPath in @($propsPath, $pluginProjectPath, $pluginInfoPath, $testProjectPath, $readmePath, $changelogPath, $licensePath, $bugReportTemplatePath)) {
    if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) {
        throw "Required file not found: '$requiredPath'"
    }
}

# 1. Read and validate version + GUID parity
$pluginInfoText = [System.IO.File]::ReadAllText($pluginInfoPath, [System.Text.Encoding]::UTF8)
$guidMatch = [regex]::Match($pluginInfoText, 'public const string Guid\s*=\s*"([^"]+)";')
$pluginVerMatch = [regex]::Match($pluginInfoText, 'public const string Version\s*=\s*"([^"]+)";')
if (-not $guidMatch.Success -or -not $pluginVerMatch.Success) {
    throw "Could not parse Guid and Version constants from '$pluginInfoPath'."
}

$modGuid = $guidMatch.Groups[1].Value.Trim()
$version = $pluginVerMatch.Groups[1].Value.Trim()
if ($modGuid -notmatch $forgeGuidPattern) {
    throw "PluginInfo.Guid '$modGuid' does not match Forge Mod::GUID_REGEX ('$forgeGuidPattern')."
}
if ($version -notmatch $semverPattern) {
    throw "Invalid PluginInfo.Version '$version' in '$pluginInfoPath' (expected bare SemVer X.Y.Z for Forge compatibility)."
}

$versionPropsSourcePath = if ($isSpt41) { $pluginProjectPath } else { $propsPath }
$versionPropsSourceLabel = if ($isSpt41) { "$pluginProjectName.csproj" } else { "Directory.Build.props" }
[xml]$versionPropsXml = [System.IO.File]::ReadAllText($versionPropsSourcePath, [System.Text.Encoding]::UTF8)
$propsVersion = ([string]($versionPropsXml.Project.PropertyGroup.Version | Select-Object -First 1)).Trim()
$assemblyVersion = ([string]($versionPropsXml.Project.PropertyGroup.AssemblyVersion | Select-Object -First 1)).Trim()
$fileVersion = ([string]($versionPropsXml.Project.PropertyGroup.FileVersion | Select-Object -First 1)).Trim()

if ($propsVersion -ne $version) {
    throw "PluginInfo.Version '$version' does not match $versionPropsSourceLabel <Version> '$propsVersion'."
}
if ($assemblyVersion -ne "$version.0") {
    throw "<AssemblyVersion> '$assemblyVersion' must equal '$version.0' in $versionPropsSourceLabel."
}
if ($fileVersion -ne "$version.0") {
    throw "<FileVersion> '$fileVersion' must equal '$version.0' in $versionPropsSourceLabel."
}

if (-not $isSpt41) {
    $bugReportText = [System.IO.File]::ReadAllText($bugReportTemplatePath, [System.Text.Encoding]::UTF8)
    $bugVerMatch = [regex]::Match($bugReportText, '(?ms)^\s*id:\s*mod-version\s*\r?\n(?:(?!^\s*-\s*type:).)*?^\s*placeholder:\s*"([^"]+)"')
    if (-not $bugVerMatch.Success -or $bugVerMatch.Groups[1].Value.Trim() -ne $version) {
        throw "bug_report.yml mod-version placeholder does not match '$version'."
    }
}

$zipName = "VitalSurgery-$version.zip"
$readmeText = [System.IO.File]::ReadAllText($readmePath, [System.Text.Encoding]::UTF8)
if (-not $readmeText.Contains($zipName, [System.StringComparison]::Ordinal)) {
    throw "README.md does not reference expected archive filename '$zipName'."
}

$changelogText = [System.IO.File]::ReadAllText($changelogPath, [System.Text.Encoding]::UTF8)
$escapedVer = [regex]::Escape($version)
$changelogHeaderMatches = [regex]::Matches($changelogText, "(?m)^## \[$escapedVer\](?:\s|$)")
if ($changelogHeaderMatches.Count -ne 1) {
    throw "CHANGELOG.md must contain exactly one '## [$version]' section (found $($changelogHeaderMatches.Count))."
}

$sectionStart = $changelogHeaderMatches[0].Index + $changelogHeaderMatches[0].Length
$nextHeaderMatch = [regex]::Match($changelogText.Substring($sectionStart), '(?m)^## \[')
$releaseNotesBody = if ($nextHeaderMatch.Success) {
    $changelogText.Substring($sectionStart, $nextHeaderMatch.Index).Trim()
} else {
    $changelogText.Substring($sectionStart).Trim()
}
if ([string]::IsNullOrWhiteSpace($releaseNotesBody) -or $releaseNotesBody.Contains("<!-- TODO", [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "CHANGELOG.md section '## [$version]' is empty or still contains a TODO placeholder."
}

$effectiveTag = if ([string]::IsNullOrWhiteSpace($TagName)) { "v$version" } else { $TagName.Trim() }
if ($effectiveTag -ne "v$version" -and $effectiveTag -ne $version) {
    throw "TagName '$effectiveTag' does not match version '$version' (expected 'v$version' or '$version')."
}

Write-Host "Validated Vital Surgery v$version ($Target, GUID: $modGuid)."

# 2. Build target track & run Core tests (stamp track version onto PE metadata before PE verification)
Write-Host "Building $pluginProjectName.csproj (Release, Version=$version)..."
& dotnet build $pluginProjectPath -c Release --nologo "-p:Version=$version" "-p:AssemblyVersion=$version.0" "-p:FileVersion=$version.0"
if ($LASTEXITCODE -ne 0) {
    throw "dotnet build failed with exit code $LASTEXITCODE."
}

if (-not $SkipTests) {
    Write-Host "Running VitalSurgery.Core.Tests (Release, Version=$version)..."
    & dotnet test $testProjectPath -c Release --nologo "-p:Version=$version" "-p:AssemblyVersion=$version.0" "-p:FileVersion=$version.0"
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet test failed with exit code $LASTEXITCODE."
    }
}

# 3. Verify compiled DLL PE metadata
$pluginDllPath = [System.IO.Path]::Combine($buildOutDir, $pluginDllName)
$coreDllPath = [System.IO.Path]::Combine($buildOutDir, "VitalSurgery.Core.dll")

foreach ($dllPath in @($pluginDllPath, $coreDllPath)) {
    if (-not (Test-Path -LiteralPath $dllPath -PathType Leaf)) {
        throw "Expected compiled assembly not found: '$dllPath'"
    }
    $asmName = [System.Reflection.AssemblyName]::GetAssemblyName($dllPath)
    if ($null -eq $asmName.Version -or "$($asmName.Version.Major).$($asmName.Version.Minor).$($asmName.Version.Build)" -ne $version) {
        throw "AssemblyVersion '$($asmName.Version)' in '$dllPath' does not match '$version'."
    }
    $fileVerInfo = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($dllPath)
    $fileVerCore = "$($fileVerInfo.FileMajorPart).$($fileVerInfo.FileMinorPart).$($fileVerInfo.FileBuildPart)"
    if ($fileVerCore -ne $version) {
        throw "FileVersion '$($fileVerInfo.FileVersion)' in '$dllPath' does not match '$version'."
    }
    $productVer = if ($null -ne $fileVerInfo.ProductVersion) { $fileVerInfo.ProductVersion.Trim() } else { "" }
    if ($productVer -ne $version -and -not $productVer.StartsWith("$version+", [System.StringComparison]::Ordinal)) {
        throw "ProductVersion '$productVer' in '$dllPath' does not match '$version'."
    }
}

# 4. Build deterministic POSIX zip archive
$resolvedOutputDir = if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    [System.IO.Path]::Combine($repoRoot, "dist")
} else {
    $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDir)
}
if (-not (Test-Path -LiteralPath $resolvedOutputDir)) {
    [void](New-Item -ItemType Directory -Path $resolvedOutputDir -Force)
}

$resolvedZipPath = [System.IO.Path]::Combine($resolvedOutputDir, $zipName)
if (Test-Path -LiteralPath $resolvedZipPath) {
    Remove-Item -LiteralPath $resolvedZipPath -Force
}

$entryPairs = [System.Collections.Generic.List[PSCustomObject]]::new()
$entryPairs.Add([PSCustomObject]@{ FullName = $licensePath;   EntryName = "BepInEx/plugins/VitalSurgery/LICENSE" })
$entryPairs.Add([PSCustomObject]@{ FullName = $coreDllPath;   EntryName = "BepInEx/plugins/VitalSurgery/VitalSurgery.Core.dll" })
$entryPairs.Add([PSCustomObject]@{ FullName = $pluginDllPath; EntryName = "BepInEx/plugins/VitalSurgery/$pluginDllName" })
$entryPairs.Sort([System.Comparison[PSCustomObject]]{
    param($a, $b)
    [System.StringComparer]::Ordinal.Compare($a.EntryName, $b.EntryName)
})

$expectedEntries = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
foreach ($pair in $entryPairs) {
    [void]$expectedEntries.Add($pair.EntryName)
}

Write-Host "Creating deterministic POSIX zip archive at $resolvedZipPath..."
$deterministicZipEpoch = [System.DateTimeOffset]::new(2026, 1, 1, 0, 0, 0, [System.TimeSpan]::Zero)
$zipStream = [System.IO.File]::Open($resolvedZipPath, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None)
try {
    $archive = [System.IO.Compression.ZipArchive]::new($zipStream, [System.IO.Compression.ZipArchiveMode]::Create, $false)
    try {
        foreach ($pair in $entryPairs) {
            $entry = $archive.CreateEntry($pair.EntryName, [System.IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = $deterministicZipEpoch
            $srcStream = [System.IO.File]::OpenRead($pair.FullName)
            try {
                $dstStream = $entry.Open()
                try {
                    $srcStream.CopyTo($dstStream)
                } finally {
                    $dstStream.Dispose()
                }
            } finally {
                $srcStream.Dispose()
            }
        }
    } finally {
        $archive.Dispose()
    }
} finally {
    $zipStream.Dispose()
}

# 5. Re-verify zip structure
$verifyArchive = [System.IO.Compression.ZipFile]::OpenRead($resolvedZipPath)
try {
    if ($verifyArchive.Entries.Count -ne $expectedEntries.Count) {
        throw "Zip verification failed: expected $($expectedEntries.Count) entries, got $($verifyArchive.Entries.Count)."
    }
    $seen = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
    $prevName = $null
    foreach ($entry in $verifyArchive.Entries) {
        if ($entry.FullName.Contains('\')) {
            throw "Zip verification failed: backslash in entry '$($entry.FullName)'."
        }
        if (-not $expectedEntries.Contains($entry.FullName)) {
            throw "Zip verification failed: unexpected entry '$($entry.FullName)'."
        }
        if ($entry.Length -le 0) {
            throw "Zip verification failed: empty entry '$($entry.FullName)'."
        }
        if ($null -ne $prevName -and [System.StringComparer]::Ordinal.Compare($prevName, $entry.FullName) -ge 0) {
            throw "Zip verification failed: entries are not ordinally sorted ('$prevName' before '$($entry.FullName)')."
        }
        $prevName = $entry.FullName
        [void]$seen.Add($entry.FullName)
    }
    if ($seen.Count -ne $expectedEntries.Count) {
        throw "Zip verification failed: missing entries."
    }
} finally {
    $verifyArchive.Dispose()
}

$sha256 = (Get-FileHash -LiteralPath $resolvedZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host "Packaged and verified $resolvedZipPath ($($expectedEntries.Count) POSIX entries, SHA-256: $sha256)."

if ($PackageOnly) {
    Write-Host "PackageOnly switch set; skipping GitHub Release upload."
    exit 0
}

# 6. Publish GitHub Release
$dirtyStatus = (& git -C $repoRoot status --porcelain)
if ($LASTEXITCODE -ne 0) {
    throw "git status failed."
}
if (-not [string]::IsNullOrWhiteSpace(($dirtyStatus -join ""))) {
    throw "Working tree is not clean. Commit or stash changes before publishing a GitHub Release."
}

$notesFile = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), "vitalsurgery-release-notes-$version.md")
[System.IO.File]::WriteAllText($notesFile, $releaseNotesBody + "`n", [System.Text.UTF8Encoding]::new($false))
Push-Location $repoRoot
try {
    & gh release view $effectiveTag *> $null
    $releaseExists = ($LASTEXITCODE -eq 0)
    if ($releaseExists) {
        if (-not $Overwrite) {
            throw "GitHub Release '$effectiveTag' already exists. Pass -Overwrite to update it."
        }
        Write-Host "Updating existing GitHub Release '$effectiveTag'..."
        & gh release edit $effectiveTag --title "Vital Surgery $effectiveTag" --notes-file $notesFile
        if ($LASTEXITCODE -ne 0) { throw "gh release edit failed." }
        & gh release upload $effectiveTag $resolvedZipPath --clobber
        if ($LASTEXITCODE -ne 0) { throw "gh release upload failed." }
    } else {
        Write-Host "Creating GitHub Release '$effectiveTag'..."
        & gh release create $effectiveTag $resolvedZipPath --title "Vital Surgery $effectiveTag" --notes-file $notesFile
        if ($LASTEXITCODE -ne 0) { throw "gh release create failed." }
    }
} finally {
    Pop-Location
    if (Test-Path -LiteralPath $notesFile) {
        Remove-Item -LiteralPath $notesFile -Force
    }
}
