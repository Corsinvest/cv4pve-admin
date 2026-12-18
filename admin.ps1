#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: Copyright Corsinvest Srl
# SPDX-License-Identifier: AGPL-3.0-only

# A script run by hand in a terminal: its progress messages go to the host, in colour, on purpose.
[Diagnostics.CodeAnalysis.SuppressMessageAttribute('PSAvoidUsingWriteHost', '', Justification = 'Interactive helper script: coloured progress messages for the person running it.')]
param(
    [Parameter(Mandatory = $false)]
    [ValidateSet("build", "publish", "run", "clean-assets", "download-assets", "build-mcp-bridge", "docs-build")]
    [string]$Command = "build",

    [Parameter(Mandatory = $false)]
    [ValidateSet("docker", "binary")]
    [string]$Type = "docker",

    [Parameter(Mandatory = $false)]
    [switch]$NoInfo
)

$ErrorActionPreference = "Stop"

$projectPath = "src/Corsinvest.ProxmoxVE.Admin/Corsinvest.ProxmoxVE.Admin.csproj"
$assetsPath = "src/Corsinvest.ProxmoxVE.Admin/wwwroot"
$markerFile = "$assetsPath/.radzen-version"
$radzenAssets = @(
    "css/fluent-base.css",
    "css/fluent-dark-base.css",
    "css/fluent-dark-wcag.css",
    "css/fluent-wcag.css",
    "css/zen-base.css",
    "css/zen-dark-base.css",
    "css/zen-dark-wcag.css",
    "css/zen-wcag.css",
    "css/material3-base.css",
    "css/material3-dark-base.css",
    "css/material3-dark-wcag.css",
    "css/material3-wcag.css",
    "css/material3expressive-base.css",
    "css/material3expressive-dark-base.css",
    "css/material3expressive-dark-wcag.css",
    "css/material3expressive-wcag.css",
    "fonts/InterVariable.woff2",
    "fonts/MaterialSymbolsOutlined.woff2",
    "fonts/MaterialSymbolsRounded.woff2",
    "fonts/RobotoFlex.woff2",
    "fonts/SourceSans3VF-Italic.ttf.woff2",
    "fonts/SourceSans3VF-Upright.ttf.woff2"
)

# Get properties using MSBuild evaluation (handles Directory.Build.props inheritance automatically)
$currentVersion = (dotnet msbuild $projectPath -getProperty:Version -nologo).Trim()
$containerImageTags = (dotnet msbuild $projectPath -getProperty:ContainerImageTags -nologo).Trim()
$editionName = (dotnet msbuild $projectPath -getProperty:Edition -nologo).Trim()
$containerRepo = (dotnet msbuild $projectPath -getProperty:ContainerRepository -nologo).Trim()

if (-not $NoInfo) {
    Write-Host "Edition : $editionName" -ForegroundColor Cyan
    Write-Host "Version : $currentVersion" -ForegroundColor Cyan
    Write-Host "Action: $Command" -ForegroundColor Cyan
    Write-Host "Container Repo: $containerRepo" -ForegroundColor Cyan
}

function Invoke-DockerPrepare {
    & $PSCommandPath -Command clean-assets -NoInfo
    & $PSCommandPath -Command download-assets -NoInfo
    & $PSCommandPath -Command docs-build -NoInfo
    dotnet clean $projectPath -c Release --nologo
    if ($LASTEXITCODE -ne 0) { Write-Host "Clean failed!" -ForegroundColor Red; exit $LASTEXITCODE }
}

switch ($Command) {
    "build" {
        switch ($Type) {
            "docker" {
                Write-Host "Building Docker image..." -ForegroundColor Cyan
                Write-Host "Tags: $containerImageTags" -ForegroundColor Yellow

                # Remove existing Docker image for current version
                $imageRef = "$($containerRepo):$currentVersion"
                if (docker image inspect $imageRef 2>$null) {
                    Write-Host "  Removing existing image: $imageRef" -ForegroundColor Yellow
                    docker rmi $imageRef --force | Out-Null
                }

                Invoke-DockerPrepare

                dotnet publish $projectPath /t:PublishContainer -c Release -v:detailed
                if ($LASTEXITCODE -ne 0) { Write-Host "Build failed!" -ForegroundColor Red; exit $LASTEXITCODE }

                Write-Host "`n✓ Docker build completed!" -ForegroundColor Green
                Write-Host "Tags: $containerImageTags" -ForegroundColor Yellow
            }

            "binary" {
                Write-Host "Building binary..." -ForegroundColor Cyan

                dotnet publish $projectPath -c Release -o "./publish"
                if ($LASTEXITCODE -ne 0) { Write-Host "Build failed!" -ForegroundColor Red; exit $LASTEXITCODE }

                Write-Host "`n✓ Binary build completed!" -ForegroundColor Green
                Write-Host "Output: ./publish" -ForegroundColor Yellow
            }
        }
    }

    "publish" {
        Write-Host "Publishing Docker image to registry.hub.docker.com..." -ForegroundColor Cyan
        Write-Host "Tags: $containerImageTags" -ForegroundColor Yellow

        Invoke-DockerPrepare

        dotnet publish $projectPath /t:PublishContainer -c Release /p:ContainerRegistry=registry.hub.docker.com
        if ($LASTEXITCODE -ne 0) { Write-Host "Publish failed!" -ForegroundColor Red; exit $LASTEXITCODE }

        Write-Host "`n✓ Docker publish completed!" -ForegroundColor Green
        Write-Host "Tags: $containerImageTags" -ForegroundColor Yellow
    }

    "build-mcp-bridge" {
        Write-Host "Building MCP Bridge... " -ForegroundColor Cyan
        $projectPathMcpBridge = "$PSScriptRoot/src/Corsinvest.ProxmoxVE.Admin.McpBridge/Corsinvest.ProxmoxVE.Admin.McpBridge.csproj"
        Write-Host "Project: $projectPathMcpBridge" -ForegroundColor Yellow

        $rids = "win-x64", "linux-x64", "linux-arm64", "osx-x64", "osx-arm64"

        $outDir = "$PSScriptRoot/publish/mcp-bridge"
        New-Item -ItemType Directory -Force -Path $outDir | Out-Null

        foreach ($rid in $rids) {
            Write-Host "➡ Building for RID: $rid..." -ForegroundColor Yellow

            $assemblyName = "cv4pve-mcp-bridge-$rid"
            dotnet publish $projectPathMcpBridge `
                -c Release `
                -r $rid `
                -o $outDir `
                -p:AssemblyName=$assemblyName

            if ($LASTEXITCODE -ne 0) {
                Write-Host "❌ Build failed for RID: $rid!" -ForegroundColor Red
                exit $LASTEXITCODE
            }

            Write-Host "✅ Build succeeded for RID: $rid" -ForegroundColor Green
        }

        Write-Host "`n✓ MCP Bridge build completed!" -ForegroundColor Green
        Write-Host "Output: $outDir" -ForegroundColor Yellow
    }

    "download-assets" {
        $json = dotnet msbuild $projectPath -getItem:PackageVersion -nologo | ConvertFrom-Json
        $radzenVersion = ($json.Items.PackageVersion | Where-Object { $_.Identity -eq "Radzen.Blazor" }).Version
        if (-not $radzenVersion) {
            Write-Error "Could not find Radzen.Blazor version in PackageVersion items"
            exit 1
        }

        if (Test-Path $markerFile) {
            $installedVersion = (Get-Content $markerFile).Trim()
            $missing = $radzenAssets | Where-Object { -not (Test-Path "$assetsPath/$_") }
            if ($installedVersion -eq $radzenVersion -and -not $missing) {
                Write-Host "Assets already at Radzen.Blazor v$radzenVersion, skipping download." -ForegroundColor DarkGray
                break
            }
            if ($installedVersion -eq $radzenVersion) {
                Write-Host "Missing assets: $($missing -join ', '), re-downloading..." -ForegroundColor Yellow
            }
            else {
                Write-Host "Assets version mismatch (installed: $installedVersion, required: $radzenVersion), re-downloading..." -ForegroundColor Yellow
            }
        }

        Write-Host "Downloading assets (Radzen.Blazor v$radzenVersion)..." -ForegroundColor Cyan

        $baseUrl = "https://raw.githubusercontent.com/radzenhq/radzen-blazor/refs/tags/v$radzenVersion/RadzenBlazorDemos/wwwroot"

        $success = $true
        foreach ($asset in $radzenAssets) {
            $dest = "$assetsPath/$asset"
            $fileName = [System.IO.Path]::GetFileName($dest)
            $url = "$baseUrl/$asset"
            Write-Host "  Downloading $fileName..." -ForegroundColor Yellow
            $dir = [System.IO.Path]::GetDirectoryName($dest)
            if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
            try {
                Invoke-WebRequest -Uri $url -OutFile $dest -ErrorAction Stop
            }
            catch {
                Write-Warning "Failed to download $fileName. Error: $_"
                $success = $false
            }
        }

        if ($success) {
            Set-Content -Path $markerFile -Value $radzenVersion -NoNewline
            Write-Host "Assets downloaded successfully (v$radzenVersion)." -ForegroundColor Green
        }
    }

    "clean-assets" {
        Write-Host "Cleaning downloaded assets..." -ForegroundColor Cyan

        @($markerFile) + ($radzenAssets | ForEach-Object { "$assetsPath/$_" }) | ForEach-Object {
            if (Test-Path $_) {
                Remove-Item $_
                Write-Host "  Removed: $_" -ForegroundColor Yellow
            }
        }
    }

    "docs-build" {
        # Builds the documentation site (Astro Starlight, needs Node.js) into docs/dist-help/ with the /help base path.
        # Required before `dotnet publish`, which embeds it into the published app via Docs.props.
        $docsPath = "$PSScriptRoot/docs"
        Write-Host "Building documentation site into $docsPath/dist-help/..." -ForegroundColor Cyan
        npm --prefix $docsPath ci
        if ($LASTEXITCODE -ne 0) { Write-Host "npm ci failed!" -ForegroundColor Red; exit $LASTEXITCODE }
        $env:DOCS_BASE = "help"
        npm --prefix $docsPath run build:help
        $buildExitCode = $LASTEXITCODE
        Remove-Item Env:DOCS_BASE
        if ($buildExitCode -ne 0) { Write-Host "Documentation build failed!" -ForegroundColor Red; exit $buildExitCode }
        Write-Host "✓ Documentation site built at $docsPath/dist-help/" -ForegroundColor Green
    }

    "run" {
        $composeFile = "docker-compose-$($editionName.ToLower()).yaml"
        $env:CV4PVE_ADMIN_TAG = $currentVersion
        $env:DATA_DIR = "./data/$($editionName.ToLower())"
        Write-Host "Starting docker compose ($composeFile)..." -ForegroundColor Cyan
        Push-Location "$PSScriptRoot/src/docker"

        try {
            docker compose -f $composeFile up
        }
        finally {
            Write-Host "`nStopping services..." -ForegroundColor Yellow
            docker compose -f $composeFile down
            Pop-Location
        }

        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
}

Write-Host "`nDone!" -ForegroundColor Green
