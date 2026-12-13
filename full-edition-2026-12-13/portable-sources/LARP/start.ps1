param([switch]$Configure, [switch]$SeriesX, [switch]$Check, [switch]$CheckInput, [switch]$ToolboxOwned,[switch]$OfficialNR)
if($ToolboxOwned -and [Console]::In.ReadLine() -ne "LARP_TOOLBOX_OWNED"){throw "Toolbox session was not attached."}
# The WinForms toolbox reads both redirected child streams as UTF-8.
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$OutputEncoding=[Console]::OutputEncoding
$ErrorActionPreference='Stop'
$homeDir=$PSScriptRoot

function Get-PortableComponent([string]$local,[string]$name,[string]$required) {
 if(Test-Path -LiteralPath (Join-Path $local $required) -PathType Leaf){return $local}
 $root=Join-Path (Split-Path -Parent $homeDir) '统一工具箱源码\共享组件'
 $common=Join-Path $root $name
 if(Test-Path -LiteralPath (Join-Path $common $required) -PathType Leaf){return $common}
 return $local
}
$toolboxPython=Get-PortableComponent (Join-Path $homeDir 'python') 'python' 'python.exe'

function Set-InputProfileEnvironment {
 foreach($name in 'LARP_INPUT_PROFILE','LARP_CONTROLS','LARP_PROMPTS','LARP_CONTROLS_INI'){
  Remove-Item -LiteralPath "Env:$name" -ErrorAction SilentlyContinue
 }
 $profileFile=Join-Path $homeDir 'input-profile.txt'
 if(!(Test-Path -LiteralPath $profileFile -PathType Leaf)){return}
 $profile=(Get-Content -LiteralPath $profileFile -TotalCount 1).Trim()
 if(!$profile -or $profile -eq 'game'){return}
 if($profile -notin 'gta5','controller','custom'){throw '键鼠配置无效，请在 LARP 便携工具箱里重新选择。'}
 if($profile -eq 'controller'){$env:LARP_CONTROLS='pad';$env:LARP_PROMPTS='xbox';return}
 $env:LARP_CONTROLS='mnk'
 $env:LARP_PROMPTS='keys'
 if($profile -eq 'gta5'){$env:LARP_INPUT_PROFILE='gta5';return}
 $file=Join-Path $homeDir 'controls.custom.ini'
 if(!(Test-Path -LiteralPath $file -PathType Leaf)){throw '自定义键位文件不存在，请在工具箱重新保存。'}
 $env:LARP_CONTROLS_INI=$file
}
if($CheckInput){
 Set-InputProfileEnvironment
 [pscustomobject]@{profile=$env:LARP_INPUT_PROFILE;controls=$env:LARP_CONTROLS;prompts=$env:LARP_PROMPTS;file=$env:LARP_CONTROLS_INI} | ConvertTo-Json -Compress
 return
}

function Write-PortableHotkeys([bool]$English,[bool]$Personal,[bool]$Native,[bool]$Radio,[bool]$Trainer) {
 if($English){
  $f1=if($Personal -or $Native){'F1 Fullscreen/windowed'}else{'F1 Unassigned (Alt+Enter: fullscreen)'}
  $f2=if($Radio){'F2 Subtitle settings'}else{'F2 Subtitle helper unavailable'}
  $f4=if($Trainer){'Trainer: see toolbox selection (LUNA F8; others F12)'}else{'Trainer disabled'}
  $f5=if($Radio){'F5 Toggle subtitles'}else{'F5 Subtitle helper unavailable'}
  $f6=if($Personal){'F6 Custom HUD'}elseif($Native){'F6 Performance HUD'}else{'F6 No custom HUD'}
  Write-Output "[Hotkeys] $f1 | $f2 | F3 Unassigned"
  Write-Output "[Hotkeys] $f4 | $f5 | $f6"
  Write-Output '[Hotkeys] F7 First-person | F8 Vehicle camera recenter (if supported)'
  Write-Output '[Hotkeys] F9 Built-in performance panel | F10 Graphics settings'
 }else{
  $f1=if($Personal -or $Native){'F1 全屏/窗口'}else{'F1 未配置（Alt+Enter 全屏）'}
  $f2=if($Radio){'F2 字幕设置'}else{'F2 字幕组件不可用'}
  $f4=if($Trainer){'修改器按键见工具箱（LUNA 为 F8，其余为 F12）'}else{'修改器未启用'}
  $f5=if($Radio){'F5 字幕开关'}else{'F5 字幕组件不可用'}
  $f6=if($Personal){'F6 自用 HUD'}elseif($Native){'F6 性能面板'}else{'F6 无自用 HUD'}
  Write-Output "[快捷键] $f1 | $f2 | F3 未配置"
  Write-Output "[快捷键] $f4 | $f5 | $f6"
  Write-Output '[快捷键] F7 第一人称 | F8 载具镜头回正（支持时）'
  Write-Output '[快捷键] F9 内置性能面板 | F10 图形设置'
 }
}
function Read-PortableLaunchLog($state,[bool]$final=$false) {
 $lines=[regex]::Split(($state.Pending+$state.Reader.ReadToEnd()),'\r?\n')
 $state.Pending=$lines[-1]
 $limit=if($final){$lines.Length}else{$lines.Length-1}
 for($i=0;$i -lt $limit;$i++){
  $line=$lines[$i] -replace '\x1B\[[0-?]*[ -/]*[@-~]',''
  if($line -match '(?:^|\s)(?:ERROR|WARN)\s|^fatal\b|panicked at|device removed|access violation|host device: D3D12 device made|host pipeline workers: started|pipelines: keeping previously|pre[ -]?(?:warm|compil)|\bpipelines?\b.{0,100}\b(?:pending|processed|remaining|ready)\b|frame generation by .+ at the start|the title.s first settings apply'){
   Write-Output "[Engine] $line"
  }
 }
}
function Watch-PortableLaunch($gameProcess,[string]$directory,[bool]$English) {
 $readers=@()
 try {
  foreach($name in @('play.log','play.log.err')){
   $stream=[IO.File]::Open((Join-Path $directory $name),[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
   $readers+=@(@{Reader=[IO.StreamReader]::new($stream,[Text.Encoding]::UTF8);Pending=''})
  }
  while(!$gameProcess.WaitForExit(500)){
   foreach($state in $readers){Read-PortableLaunchLog $state}
  }
  foreach($state in $readers){Read-PortableLaunchLog $state $true}
 }catch{
  if($English){Write-Output 'Live log unavailable. Full logs are still saved to disk.'}
  else{Write-Output '实时日志读取失败，完整日志仍会保存到磁盘。'}
 }finally{
  foreach($state in $readers){$state.Reader.Dispose()}
 }
}
$lang=Join-Path $homeDir 'toolbox-language.txt'
$english=(Test-Path -LiteralPath $lang -PathType Leaf) -and ((Get-Content -LiteralPath $lang -TotalCount 1).Trim() -eq 'en')
if(!$Configure -and !$Check){
 if($english){Write-Output '[Startup] Checking game and runtime files…'}else{Write-Output '[启动] 正在检查游戏和运行库…'}
}
$gameFile=Join-Path $homeDir 'game-dir.txt'
$officialExe=$null
if($OfficialNR){
 . (Join-Path (Split-Path -Parent $homeDir) '统一工具箱源码\official-dlss5.ps1')
 $officialBin=Join-Path $homeDir 'bin'
 $officialDll=Get-PortableComponent (Join-Path $officialBin 'dlss') 'dlss' 'nvngx_dlss.dll'
 $officialExe=Assert-OfficialNeuralRendering 'L' $officialBin $officialDll
 if($Check){Write-Host '[DLSS 5] RTX 50 与驱动就绪；未启动游戏。';return}
 if(!(Test-Path -LiteralPath $gameFile -PathType Leaf)){throw '显卡检测通过。请先在 L 组设置游戏目录，再从此入口启动。'}
}
function TitlePath([string]$g){Join-Path $g 'game_scarlett_master.exe'}
if($Configure -or !(Test-Path -LiteralPath $gameFile)){
 if($Check){throw '尚未设置游戏目录。'}
 $g=(Read-Host '粘贴游戏文件夹路径（含 game_scarlett_master.exe）').Trim().Trim('"')
 if(!$g -or !(Test-Path -LiteralPath (TitlePath $g) -PathType Leaf)){throw '选错目录：没有找到 game_scarlett_master.exe。'}
 $resolved=(Resolve-Path -LiteralPath $g).ProviderPath
 [IO.File]::WriteAllText($gameFile,$resolved,[Text.UTF8Encoding]::new($true))
 if($Configure){Write-Host '已保存游戏目录。';return}
}
$game=(Get-Content -LiteralPath $gameFile -TotalCount 1).Trim()
$title=TitlePath $game
if(!(Test-Path -LiteralPath $title -PathType Leaf)){throw '游戏目录无效，请重新运行「设置游戏目录」。'}
$bin=Join-Path $homeDir 'bin'
$exe=Join-Path $bin 'larp.exe'
$pending=Join-Path $bin 'larp.next.exe'
$hashfile=Join-Path $bin 'larp.next.sha256'
if(!$OfficialNR -and !$Check -and (Test-Path -LiteralPath $pending -PathType Leaf)){
 if(Get-Process larp,larp-xefg,larp-dlssnr-official,larp-df-dlssnr-official -ErrorAction SilentlyContinue){throw '请先退出当前 LARP，再启动以应用更新。'}
 $expected=(Get-Content -LiteralPath $hashfile -TotalCount 1).Trim()
 if($expected -notmatch '^[0-9A-Fa-f]{64}$' -or (Get-FileHash -LiteralPath $pending -Algorithm SHA256).Hash -ne $expected){throw '待更新程序校验不一致，未替换。'}
 $rollback=Join-Path $bin ('larp.before-'+[Guid]::NewGuid().ToString('N')+'.bak')
 [IO.File]::Replace($pending,$exe,$rollback,$false)
 Remove-Item -LiteralPath $hashfile
 Write-Host '已应用新版 LARP。'
}
if(!(Test-Path -LiteralPath $exe -PathType Leaf)){throw '未找到 LARP\bin\larp.exe，请完整解压。'}
if(!(Test-Path -LiteralPath (Join-Path $bin 'D3D12\D3D12Core.dll') -PathType Leaf) -or !(Test-Path -LiteralPath (Join-Path $bin 'SDL3.dll') -PathType Leaf)){throw '运行库 DLL 不全，请在「LARP 便携工具箱」点「补运行库 DLL」。'}
if($Check){Write-Host '启动文件、游戏路径和必需运行库校验通过（未运行游戏）。';return}
if(Get-Process larp,larp-xefg,larp-dlssnr-official,larp-df-dlssnr-official -ErrorAction SilentlyContinue){throw '已有 LARP 在运行，请先退出。'}
$opt=@{frame_rate='default';stream_budget='default'}
foreach($line in Get-Content -LiteralPath (Join-Path $homeDir 'options.ini') -Encoding UTF8){
 $v=($line -replace '[;#].*$','').Trim()
 if(!$v){continue}
 if($v -notmatch '^(frame_rate|stream_budget)\s*=\s*([a-z0-9]+)$'){throw "无法识别的选项：$v"}
 $opt[$Matches[1]]=$Matches[2]
}
if($opt.frame_rate -notin 'default','30','40','60'){throw 'frame_rate 仅支持 default/30/40/60。'}
if($opt.stream_budget -notmatch '^(default|[1-9][0-9]{0,6})$'){throw 'stream_budget 仅支持 default 或 MB 整数。'}
Get-ChildItem Env:LARP_* | ForEach-Object { Remove-Item -LiteralPath "Env:$($_.Name)" }
# Keep F1 borderless under DWM composition so the F6 desktop overlay can draw over it.
$env:LARP_BORDERLESS_COMPOSED='1'
Set-InputProfileEnvironment
$env:LARP_CACHE_DIR=Join-Path $homeDir 'cache'
$env:LARP_DATA_DIR=Join-Path $homeDir 'data'
$env:LARP_DLSS_PATH=Get-PortableComponent (Join-Path $bin 'dlss') 'dlss' 'nvngx_dlss.dll'
$env:LARP_FSR_PATH=Get-PortableComponent (Join-Path $bin 'fsr') 'fsr' 'amd_fidelityfx_loader_dx12.dll'
$fgProfile=Join-Path $homeDir 'framegen-profile.txt'
if($OfficialNR){
 $exe=$officialExe
 $env:LARP_CACHE_DIR=Join-Path $homeDir 'cache-dlss5'
 $env:LARP_DLSS_NR='1'
 $env:LARP_FRAME_GENERATION='off'
 Write-Output '[DLSS 5] NVIDIA 官方后端已通过预检；本次不启用帧生成。'
}else{& (Join-Path $homeDir 'framegen-profile.ps1') -Apply -ProfilePath $fgProfile}
if($env:LARP_XEFG_ENGINE){
 $exe=$env:LARP_XEFG_ENGINE
  $env:LARP_SHADER_REPLACE=Join-Path $bin 'shader-replace-legacy-126'
 Remove-Item Env:LARP_XEFG_ENGINE
 $env:LARP_CACHE_DIR=Join-Path $homeDir 'cache-xefg'
 if($english){Write-Output '[Frame generation] Using XeSS engine and a separate pipeline cache. Reopen frame settings to return to the stock engine.'}
 else{Write-Output '[帧生成] 正在使用 XeSS 引擎和独立管线缓存。改回其他插帧方式并重启即可恢复原引擎。'}
}
$bundledLS=Join-Path (Split-Path -Parent $homeDir) '统一工具箱源码\LosslessScaling\LosslessScaling.exe'
if(!$OfficialNR -and (Test-Path -LiteralPath $bundledLS -PathType Leaf) -and (Test-Path -LiteralPath $fgProfile -PathType Leaf) -and ((Get-Content -LiteralPath $fgProfile -TotalCount 1).Trim() -match '^lsfg(2|3|4)?$')){
 if($english){Write-Output '[Frame generation] External LSFG selected; internal frame generation is off. Use the Lossless Scaling FPS display for output rate.'}
 else{Write-Output '[帧生成] 外部小黄鸭模式：内置插帧已关闭。插帧后帧率请看小黄鸭自身显示。'}
}
if($opt.frame_rate -ne 'default'){$env:LARP_FRAME_RATE=$opt.frame_rate}
$logs=Join-Path $homeDir 'logs'
New-Item -ItemType Directory -Force $env:LARP_CACHE_DIR,$env:LARP_DATA_DIR,$logs | Out-Null
$srFile=Join-Path $homeDir 'super-resolution.txt'
if(Test-Path -LiteralPath $srFile -PathType Leaf){
 $sr=(Get-Content -LiteralPath $srFile -TotalCount 1) -split ',',2
 if($sr.Count -eq 2 -and $sr[0] -in 'off','dlss','fsr' -and $sr[1] -in '1.0','0.77','0.666667','0.58','0.50','0.333333'){
  $env:LARP_UPSCALER=$sr[0]
  $env:LARP_UPSCALER_SCALE=$sr[1]
  Write-Output "[Super resolution] $($sr[0]) scale $($sr[1])"
 }
}


$preloadProfile=Join-Path $homeDir 'preload-threads.txt'
$preloadCount=0
if((Test-Path -LiteralPath $preloadProfile -PathType Leaf) -and [int]::TryParse((Get-Content -LiteralPath $preloadProfile -TotalCount 1),[ref]$preloadCount) -and $preloadCount -ge 1 -and $preloadCount -le [Math]::Min(32,[Environment]::ProcessorCount)){
 $env:LARP_PRELOAD_THREADS=[string]$preloadCount
 
 Write-Output "[Preload CPU] requested $preloadCount workers (engine may cap)"
}

$argv=@('run',('"'+$title+'"'),'--execute')
if(!$SeriesX){$argv+=@('--console','series-s')}
if($opt.stream_budget -ne 'default'){$argv+=@('--stream-budget',$opt.stream_budget)}
$argv+=@('--','-skipToIIS')
# Only claim native F1/F6 when the installed EXE matches the local HUD build.
$nativeHud=$false
try{
 $nativeHud=(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash -in @('CA778198C8B1C3F764C9607558C8DD79CA7DC592EBD3C8CBBA45D4DC88C9B111','915E094ABA3DF87409DB72E982FA9174D62103D392601E5053B107D44FEAD8EE')
}catch{}
# Let the personal overlay own F1/F6; never activate both hotkey handlers.
$hud=Join-Path $homeDir 'hud.py'
$personalHud = (Test-Path -LiteralPath $hud -PathType Leaf) -and
 (Test-Path -LiteralPath (Join-Path $homeDir 'portable_hotkeys.py') -PathType Leaf) -and
 (Test-Path -LiteralPath (Join-Path $toolboxPython 'python.exe') -PathType Leaf)
$radio=Join-Path $homeDir 'RadioSub'
$radioAvailable=(Test-Path -LiteralPath "$radio\radio.py" -PathType Leaf) -and (Test-Path -LiteralPath "$toolboxPython\pythonw.exe" -PathType Leaf)
$trainerEnabled=(Test-Path -LiteralPath (Join-Path $homeDir 'mods\ghst-trainer.dll') -PathType Leaf) -or (Test-Path -LiteralPath (Join-Path $homeDir 'mods\worldsmith.dll') -PathType Leaf)
Write-PortableHotkeys $english $personalHud $nativeHud $radioAvailable $trainerEnabled
if($personalHud){$env:LARP_PERSONAL_HUD='1'}
elseif($nativeHud){$env:LARP_NATIVE_HUD_KEYS='1'}
Remove-Item Env:WORLDSMITH_DATA_DIR -ErrorAction SilentlyContinue
$worldDll = Join-Path $homeDir 'mods\worldsmith.dll'
$isLuna = (Test-Path -LiteralPath $worldDll -PathType Leaf) -and (Get-FileHash -LiteralPath $worldDll).Hash -eq 'EB4BE878B7ED207BDC55E015386AB8D63D0B73B183136AC492280B6B325E5A3A'
$worldSettings = Join-Path $homeDir $(if($isLuna){'trainer-settings\luna'}else{'trainer-settings\worldsmith'})
if (Test-Path -LiteralPath (Join-Path $worldSettings 'settings.txt') -PathType Leaf) { $env:WORLDSMITH_DATA_DIR = $worldSettings }
$qqEntry=Join-Path (Split-Path -Parent $homeDir) '统一工具箱源码\共享组件\QQ.Radio\qq-launch-companion.ps1'
$qqReady=$false
$env:QQ_RADIO_CAPTURE_HELPER=$null
$env:VODKA_QQ_RADIO_STATE=$null
if(Test-Path -LiteralPath $qqEntry -PathType Leaf){
 . $qqEntry
 $qqReady=Enable-ToolboxQQRadio -Project $homeDir -Engine $exe -Loopback (Join-Path $homeDir 'RadioSub\loopback.exe')
}
$p=Start-Process -FilePath $exe -ArgumentList $argv -WorkingDirectory $homeDir -PassThru -NoNewWindow -RedirectStandardOutput (Join-Path $logs 'play.log') -RedirectStandardError (Join-Path $logs 'play.log.err')
$env:QQ_RADIO_CAPTURE_HELPER=$null
$env:VODKA_QQ_RADIO_STATE=$null
$null=$p.Handle
if($qqReady){Start-ToolboxQQLyrics -Project $homeDir -Python (Join-Path $toolboxPython 'pythonw.exe') -GameId $p.Id}
if($english){Write-Output "[Startup] Game process started (PID $($p.Id)). Full logs: logs\play.log and logs\play.log.err."}
else{Write-Output "[启动] 游戏进程已创建（PID $($p.Id)）。完整日志：logs\play.log 和 logs\play.log.err。"}
if($personalHud){
 try {
  $logForHud=Join-Path $logs 'play.log.err'
  $hudArgs=@(('"'+$hud+'"'),('"'+$logForHud+'"'),([string]$p.Id),'--exit-with-game')
  Start-Process -FilePath "$toolboxPython\python.exe" -ArgumentList $hudArgs -WorkingDirectory $homeDir -WindowStyle Hidden -RedirectStandardError (Join-Path $logs 'hud-error.log') -RedirectStandardOutput (Join-Path $logs 'hud-output.log') | Out-Null
 } catch { Write-Warning '性能 HUD 未能启动；仍可按 F9 使用性能面板。' }
}
if($radioAvailable){
 try{Start-Process -FilePath "$toolboxPython\pythonw.exe" -ArgumentList @(('"'+"$radio\radio.py"+'"'),([string]$p.Id)) -WorkingDirectory $radio -WindowStyle Hidden | Out-Null}catch{Write-Warning '字幕未启动，游戏照常运行。'}
}
$netEaseHelper=Join-Path (Split-Path -Parent $homeDir) '统一工具箱源码\共享组件\NetEase.Radio\native-lyrics-companion.ps1'
if(Test-Path -LiteralPath $netEaseHelper -PathType Leaf){
 . $netEaseHelper
 Start-NetEaseRadioLyrics -Project $homeDir -Python (Join-Path $toolboxPython 'pythonw.exe') -GameId $p.Id
}
Watch-PortableLaunch $p $logs $english
$p.WaitForExit()
$code=$p.ExitCode
try{
 . (Join-Path $homeDir 'crash-report.ps1')
 $lang=Join-Path $homeDir 'toolbox-language.txt'
 $english=(Test-Path -LiteralPath $lang -PathType Leaf) -and ((Get-Content -LiteralPath $lang -TotalCount 1).Trim() -eq 'en')
 Write-LarpExitReport -Code $code -LogDirectory $logs -English:$english
}catch{
 Write-Host "Game exited ($code). Logs: LARP\logs\play.log.err and play.log"
}
exit $code
