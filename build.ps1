param(
    [string]$Dest = (Join-Path $PSScriptRoot 'dist'),
    [switch]$Test
)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not [Environment]::Is64BitOperatingSystem -or -not (Test-Path -LiteralPath $compiler)) {
    throw '需要 Windows x64 和 .NET Framework 4.x 的 C# 编译器。'
}

function Invoke-PetCompiler([string[]]$Arguments) {
    & $compiler @Arguments
    if ($LASTEXITCODE -ne 0) { throw '编译失败。请查看上方的编译器输出。' }
}

$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Dest)
$null = [IO.Directory]::CreateDirectory($output)
Push-Location -LiteralPath $PSScriptRoot
try {
    $opts = @('/nologo','/platform:x64','/optimize+','/codepage:65001','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
    $core = @('src\Pose.cs','src\Motion.cs','src\InputPulse.cs','src\Layer.cs','src\PetSettings.cs','src\Art.cs')
    $checks = @('inputtest','RoutineCheck','RegressionCheck','GlanceCheck','FadeCheck')
    $docs = @('docs\使用说明.txt','LICENSE','docs\素材说明.txt')
    $resources = @('/win32icon:assets\pet.ico','/resource:assets\bust.png,bust',
                   '/resource:assets\props.png,props','/resource:assets\idle.png,idle',
                   '/resource:assets\sleep-frames.png,sleepFrames','/resource:assets\drink-layers.png,drinkLayers')
    $checks += @('KeyCheck','ExpressionCheck','OcclusionCheck')
    $docs += @('assets\CHARACTER-NOTICE.txt','docs\操作指南.html','docs\动作一览.png','docs\动作预览.mp4')
    foreach ($item in $docs) {
        if (-not (Test-Path -LiteralPath $item -PathType Leaf)) { throw "缺少随附文件 $item" }
    }
    $app = Join-Path $output 'GPT娘键鼠桌宠.exe'
    Invoke-PetCompiler ($opts + $resources + @('/target:winexe',"/out:$app",'src\Pet.cs','src\SelfTest.cs') + $core)
    foreach ($item in $docs) {
        $destFile = Join-Path $output (Split-Path $item -Leaf)
        if ((Resolve-Path -LiteralPath $item).Path -ne $destFile) {
            Copy-Item -LiteralPath $item -Destination $destFile -Force
        }
    }
    Write-Output '编译完成，使用说明与程序已放在同一目录。'
    if ($Test) {
        $testDir = Join-Path $PSScriptRoot 'artifacts\tests'
        $null = [IO.Directory]::CreateDirectory($testDir)
        foreach ($testName in $checks) {
            $exe = Join-Path $testDir "$testName.exe"
            Invoke-PetCompiler ($opts + $resources + @('/target:exe','/nowarn:0649',"/out:$exe","tests\$testName.cs") + $core)
            Push-Location -LiteralPath $testDir
            try {
                & $exe
                if ($LASTEXITCODE -ne 0) { throw "测试失败 $testName" }
            } finally { Pop-Location }
        }
    }
} finally { Pop-Location }
