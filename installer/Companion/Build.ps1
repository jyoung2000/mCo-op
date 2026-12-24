# From a VS x64 developer shell with Qt 6.11.2, Ninja, CMake and a JDK 17.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Work)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if (Test-Path $Work) { throw 'Select a fresh build directory.' }
$Work = (New-Item -Type Directory -Path $Work).FullName
Push-Location $Work
try {
    $url = 'https://github.com/jyoung2000/mCo-op/releases/download/installer-v0.1.8/MCo-op-Prism-source.zip'
    Invoke-WebRequest $url -OutFile fork.zip
    if ((Get-FileHash fork.zip).Hash -ne 'e2a8500974ad070d651d06cc68a61bd6cc7b16be53bce5e0a92ceaf3b4d3ac56') { throw 'Unexpected source archive' }
    [IO.Compression.ZipFile]::ExtractToDirectory("$Work/fork.zip", $Work)
    Set-Location MCo-op-Companion
    git init -q
    git config core.autocrlf false
    git apply --unidiff-zero "$PSScriptRoot/editor.patch"
    foreach ($dep in @(
        @('libraries/libnbtplusplus','PrismLauncher/libnbtplusplus','3538933614059f0f44388a2b16f3db25ce42285b'),
        @('cmake/vcpkg','microsoft/vcpkg','908da3a305a0a8028d9602ab241b433652b3df69')
    )) {
        $dir,$repo,$revision = $dep
        git init -q $dir
        git -C $dir config core.autocrlf false
        git -C $dir remote add origin "https://github.com/$repo.git"
        git -C $dir fetch --no-tags --depth 1 origin $revision
        git -C $dir checkout -q --detach FETCH_HEAD
        if ((git -C $dir rev-parse HEAD) -ne $revision) { throw 'Submodule mismatch' }
    }
    git add --all
    git -c user.name='MCo-op Build' -c user.email='build@localhost' commit -q -m 'Build the pinned MCo-op Companion sources'
    $env:VCPKG_ROOT = "$PWD/cmake/vcpkg"
    $env:Qt6_DIR = $env:QT_ROOT_DIR
    cmake --preset default -DVCPKG_HOST_TRIPLET=x64-windows -DVCPKG_TARGET_TRIPLET=x64-windows -DENABLE_LTO=OFF -DLauncher_BUILD_PLATFORM=MCo-op -DLauncher_MSA_CLIENT_ID= -DLauncher_UPDATER_GITHUB_REPO=
    cmake --build --preset default --config Release --parallel 4
    cmake --install build --config Release
    cmake --install build --config Release --component portable
    $crt = Get-ChildItem "$env:VCToolsRedistDir/x64/Microsoft.VC*.CRT" -Directory | Select-Object -First 1
    if (!$crt) { throw 'MSVC runtime not found' }
    Copy-Item "$($crt.FullName)/*.dll" install/
    Copy-Item LICENSE install/COPYING.txt
    foreach ($required in 'prismlauncher.exe','Qt6Widgets.dll','platforms/qwindows.dll','portable.txt','msvcp140.dll') {
        if (!(Test-Path "install/$required")) { throw "Missing $required" }
    }
    [IO.Compression.ZipFile]::CreateFromDirectory("$PWD/install", "$Work/Editor.zip")
    Get-FileHash "$Work/Editor.zip" | Format-List
    ctest --preset ci --build-config Release --output-on-failure
} finally {
    Pop-Location
}
