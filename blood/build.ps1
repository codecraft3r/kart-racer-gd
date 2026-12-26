param([string]$Compiler, [switch]$CoreOnly)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (!$Compiler) {
    $Compiler = Join-Path $root '../artifacts/harness/blood023/bin/blood.exe'
    if (!(Test-Path $Compiler)) { $Compiler = (Get-Command blood -ErrorAction Stop).Source }
}
$Compiler = (Resolve-Path $Compiler).Path
if ((& $Compiler --version) -notlike 'blood 0.0.23 *') { throw 'Use Blood 0.0.23 to build this snapshot.' }
if (!$env:BLOOD_CLANG -and !(Get-Command clang -ErrorAction SilentlyContinue)) {
    $llvm = Get-ChildItem 'C:/Program Files/dotnet/packs/Microsoft.NET.Runtime.Emscripten*/8*/tools/bin/clang.exe' |
        Sort-Object FullName -Descending | Select-Object -First 1
    if (!$llvm) { throw 'Add LLVM clang and wasm-ld to PATH.' }
    $env:PATH = $llvm.DirectoryName + ';' + $env:PATH
}
Push-Location (Join-Path $root 'core')
try {
    & $Compiler build taxi --target wasm32-unknown-unknown --emit cdylib -o ../public/taxi.wasm
    if ($LASTEXITCODE) { throw "Blood compilation failed ($LASTEXITCODE)" }
    if (!$CoreOnly) {
        Set-Location $root
        node assets.mjs
        if ($LASTEXITCODE) { throw 'Asset preparation failed' }
        node node_modules/vite/bin/vite.js build
        if ($LASTEXITCODE) { throw 'Browser build failed' }
    }
} finally { Pop-Location }
