# 美术与预览工具

常规构建直接使用 `assets` 下的图集。更换画稿时再用这里的工具。绘图逻辑使用固定画布和坐标，替换单张图片时请同步检查头部、眼睛、袖口和手指对位。

## 表情图集

在项目副本中操作。两条流程会写入同名图集，先备份自己的修改。

* 在项目根目录运行 `python tools/BakeDrinkingLayers.py`。需要 Pillow、NumPy。脚本读取 `assets/idle.png` 和 `assets/drink-look.png`，生成 `assets/drink-layers.png`。
* 在 `assets` 目录中，用 .NET Framework C# 编译器编译 `../tools/BakeSleepingEyes.cs`，引用 `System.Drawing.dll`。从该目录运行生成的程序，使用 `idle.png` 和 `sleep-look.png` 生成 `sleep-frames.png`。

## 图标和动作预览

从项目根目录运行以下 PowerShell 命令。生成结果保存在 `artifacts/art`，确认图像后再手动替换相应文件。

```powershell
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$common = @('/nologo','/codepage:65001','/optimize+','/nowarn:0649','/r:System.Drawing.dll',
    '/resource:assets\bust.png,bust','/resource:assets\props.png,props',
    '/resource:assets\idle.png,idle','/resource:assets\sleep-frames.png,sleepFrames',
    '/resource:assets\drink-layers.png,drinkLayers',
    'src\Pose.cs','src\Art.cs','src\Motion.cs')
New-Item -ItemType Directory -Force -Path artifacts\art | Out-Null
& $compiler /out:artifacts\art\Proof.exe @common tools\Proof.cs
if ($LASTEXITCODE) { throw '图标工具编译失败' }
Push-Location artifacts\art
try { .\Proof.exe } finally { Pop-Location }
```

`pet.ico` 是应用图标，`poses.png` 对应指南中的 `动作一览.png`。另有互动预览和单人图可供对照。

视频工具额外需要支持 H.264 的 FFmpeg。把 FFmpeg 放在命令搜索路径中，在上述同一 PowerShell 会话继续运行。

```powershell
$encoder = (Get-Command ffmpeg.exe -ErrorAction Stop).Source
& $compiler /out:artifacts\art\Demo.exe @common tools\Demo.cs
if ($LASTEXITCODE) { throw '预览工具编译失败' }
Push-Location artifacts\art
try { .\Demo.exe --mp4 $encoder } finally { Pop-Location }
```

将 `motion-preview.mp4` 与 `docs/动作预览.mp4` 对照。视频由动作时钟生成，不会录制桌面。更新图集后，在项目根目录再次运行带 `-Test` 的构建命令，核对六档尺寸。
