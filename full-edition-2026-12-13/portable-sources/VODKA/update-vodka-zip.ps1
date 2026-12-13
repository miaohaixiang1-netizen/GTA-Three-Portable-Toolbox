param([Parameter(Mandatory=$true)][string]$Archive,[string]$InstallRoot=$PSScriptRoot)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
$r=(Get-Item -LiteralPath $InstallRoot -ErrorAction Stop).FullName
if(!(Test-Path -LiteralPath (Join-Path $r 'vodka.exe') -PathType Leaf)){throw '请选择已有 VODKA 的目录。'}
if(Get-Process -Name 'vodka','vodka-mvfg','vodka-nr-mvfg' -ErrorAction SilentlyContinue){throw '请先退出 VODKA 游戏和预热。'}
function Check-Path([string]$p){
 $full=[IO.Path]::GetFullPath($p)
 if($full -ne $r -and !$full.StartsWith($r+'\',[StringComparison]::OrdinalIgnoreCase)){throw '目标越界。'}
 for($n=$full;$n;$n=Split-Path -Parent $n){
  if((Test-Path -LiteralPath $n) -and ((Get-Item -LiteralPath $n -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw '目标路径含链接，未更新。'}
  if($n -eq [IO.Path]::GetPathRoot($n)){break}
 }
}
Check-Path $r
$file=Get-Item -LiteralPath $Archive -ErrorAction Stop
if($file.PSIsContainer -or $file.Extension -ine '.zip' -or $file.Length -lt 64){throw '请拖入完整的 VODKA ZIP，不要拖 EXE。'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$stage=Join-Path $r ('.upgrade-'+[Guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $stage)
$z=$null;$commits=@();$backup=$null
$enc=[Text.UTF8Encoding]::new($true)
try{
 $z=[IO.Compression.ZipFile]::OpenRead($file.FullName)
 if($z.Entries.Count -gt 5000){throw '此压缩包不像 VODKA 完整升级包。'}
 $all=@{}
 foreach($e in $z.Entries){
  $n=$e.FullName.Replace('\','/').TrimEnd('/')
  if(!$n -or $n.StartsWith('/') -or $n -match '(?:^|/)\.{1,2}(?:/|$)|[:\x00-\x1f]|//'){throw 'ZIP 内有不安全路径；未修改旧版。'}
  if(!$e.Name){continue}
  if($all.ContainsKey($n)){throw 'ZIP 内有重名文件；未修改旧版。'}
  $all[$n]=$e
 }
 $candidates=@(foreach($name in $all.Keys){
  if($name -match '^(?<prefix>(?:[^/]+/)*)vodka\.exe$'){
   $pref=$Matches['prefix']
   if(@($all.Keys|Where-Object {$_.StartsWith($pref+'shader-replace/',[StringComparison]::OrdinalIgnoreCase) -and $_.EndsWith('.dxil',[StringComparison]::OrdinalIgnoreCase)}).Count -gt 0){$pref}
  }
 })
 if($candidates.Count -ne 1){throw 'ZIP 需同时包含且只对应一套 vodka.exe 和 shader-replace；未修改旧版。'}
 $prefix=[string]$candidates[0]
 $total=[long]0
 foreach($name in $all.Keys){
  if(!$name.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){continue}
  $rel=$name.Substring($prefix.Length)
  if($rel -notmatch '^(vodka\.exe|LICENSE|来源及构建\.txt|vodka-[a-z0-9.-]+-source\.zip|shader-replace/[a-f0-9]{16}\.(?:compute|pixel|vertex|mesh)\.(?:dxil|interface|views|group|bindings)|xess/(?:libxess\.dll|libxess_fg\.dll|libxell\.dll|LICENSE\.txt))$'){continue}
  $e=$all[$name]; $total+=$e.Length
  if($total -gt 536870912 -or $e.Length -gt 209715200){throw 'ZIP 解压体积异常，未修改旧版。'}
  $dest=Join-Path $stage $rel
  $d=Split-Path -Parent $dest
  if(!(Test-Path -LiteralPath $d)){[void](New-Item -ItemType Directory -Path $d)}
  [IO.Compression.ZipFileExtensions]::ExtractToFile($e,$dest,$false)
 }
 $z.Dispose();$z=$null
 $exe=Join-Path $stage 'vodka.exe'
 if(!(Test-Path -LiteralPath $exe -PathType Leaf)){throw '缺少 vodka.exe。'}
 $raw=[IO.File]::ReadAllBytes($exe)
 if($raw.Length -lt 4096 -or $raw[0] -ne 77 -or $raw[1] -ne 90){throw 'vodka.exe 不是有效的 Windows PE 程序。'}
 $pe=[BitConverter]::ToInt32($raw,60)
 if($pe -lt 64 -or $pe -gt ($raw.Length-6) -or [BitConverter]::ToUInt32($raw,$pe) -ne 0x4550 -or [BitConverter]::ToUInt16($raw,$pe+4) -ne 0x8664){throw '需要 x64 Windows 版 VODKA。'}
 $tag=[regex]::Match([Text.Encoding]::ASCII.GetString($raw),'VODKA-BUILD-ID:([a-zA-Z0-9._-]+);')
 if(!$tag.Success){throw '无法识别 VODKA 程序，无需改变压缩包文件名。'}
 $shader=Join-Path $stage 'shader-replace'
 if(!(Test-Path -LiteralPath $shader -PathType Container) -or !(Get-ChildItem -LiteralPath $shader -Filter '*.dxil' -File|Select-Object -First 1)){throw '缺少 shader-replace 着色器。'}
 $xess=Join-Path $stage 'xess'
 if(Test-Path -LiteralPath $xess){
  foreach($name in @('libxess.dll','libxess_fg.dll','libxell.dll','LICENSE.txt')){
   if(!(Test-Path -LiteralPath (Join-Path $xess $name) -PathType Leaf)){throw "ZIP 中的 XeSS 运行库不完整：缺少 $name。"}
  }
 }
 $hash=(Get-FileHash -LiteralPath $exe).Hash
 [IO.File]::WriteAllText((Join-Path $stage 'bundle-build.txt'),('Build ID: '+$tag.Groups[1].Value+[Environment]::NewLine+'SHA-256: '+$hash),$enc)
 $names=@('vodka.exe','shader-replace','bundle-build.txt')
 if(Test-Path -LiteralPath $xess){$names+='xess'}
 $names+=@(Get-ChildItem -LiteralPath $stage -File | Where-Object Name -Match '^(LICENSE|来源及构建\.txt|vodka-[a-z0-9.-]+-source\.zip)$'|ForEach-Object Name)
 foreach($name in $names){Check-Path (Join-Path $r $name)}
 $backup=Join-Path (Split-Path (Split-Path $r -Parent) -Parent) ('VODKA-升级回退-'+[Guid]::NewGuid().ToString('N'))
 [void](New-Item -ItemType Directory -Path $backup)
 if((Get-Item -LiteralPath $backup).Attributes -band [IO.FileAttributes]::ReparsePoint){throw '无效的回退目录。'}
 try{
  foreach($name in $names){
   $from=Join-Path $stage $name;$to=Join-Path $r $name;$bak=Join-Path $backup $name
   $has=Test-Path -LiteralPath $to
   if($has){Move-Item -LiteralPath $to -Destination $bak -ErrorAction Stop}
   $commits+=@(@{target=$to;old=$has;bak=$bak;done=$false})
   Move-Item -LiteralPath $from -Destination $to -ErrorAction Stop
   $commits[-1].done=$true
  }
  if((Get-FileHash -LiteralPath (Join-Path $r 'vodka.exe')).Hash -ne $hash){throw '升级后程序校验失败。'}
 }catch{
  foreach($j in $commits){
   if($j.done){Move-Item -LiteralPath $j.target -Destination (Join-Path $stage ([IO.Path]::GetFileName($j.target)))}
   if($j.old){Move-Item -LiteralPath $j.bak -Destination $j.target}
  }
  throw
 }
 Write-Output ('VODKA 程序及对应着色器已更新；没有运行压缩包里的程序。SHA-256：'+$hash)
 if(!(Test-Path -LiteralPath (Join-Path $r 'xess\libxess_fg.dll') -PathType Leaf)){Write-Warning '此 ZIP 未附 XeSS；已有运行库保留。用原版的运行库工具安装 XeSS 后再选 XeSS 档。'}
 Write-Output '切换版本首局可能需要重新预热。存档、设置和其他项目未覆盖。'
}finally{
 if($null -ne $z){$z.Dispose()}
 if((Test-Path -LiteralPath $stage) -and (Get-Item -LiteralPath $stage).FullName -eq $stage -and $stage.StartsWith($r+'\.upgrade-',[StringComparison]::OrdinalIgnoreCase)){
  Remove-Item -LiteralPath $stage -Recurse -Force
 }
}