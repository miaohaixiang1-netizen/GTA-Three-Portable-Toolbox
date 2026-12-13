$ErrorActionPreference='Stop'
[Console]::InputEncoding=[Text.UTF8Encoding]::new($false)
[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$Type=[Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager,Windows.Media.Control,ContentType=WindowsRuntime]
$AsTask=[System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.IsGenericMethod -and $_.GetGenericArguments().Length -eq 1 -and $_.GetParameters().Length -eq 1 -and $_.GetParameters()[0].ParameterType.Name -like 'IAsyncOperation?1' } | Select-Object -First 1
function Await($op,[type]$resultType){$task=$AsTask.MakeGenericMethod($resultType).Invoke($null,@($op));if(!$task.Wait(1500)){throw 'SMTC timeout'};return ,$task.Result}
$m=Await ($Type::RequestAsync()) $Type
while ($null -ne ($line=[Console]::ReadLine())) {
 $result=@{source='';status='Unknown';paused=$false}
 try {
   $sessions=@($m.GetSessions() | Where-Object {$_.SourceAppUserModelId -match '(?i)(cloudmusic|netease)'})
   $player=Get-Process -Name cloudmusic -ErrorAction SilentlyContinue | Sort-Object StartTime | Select-Object -First 1
   if($sessions.Count -eq 1 -and $player) {
     $n=$sessions[0]; $p=$n.GetPlaybackInfo()
     $result.source=$n.SourceAppUserModelId + "|" + $player.Id; $result.status=[string]$p.PlaybackStatus
     if($line.StartsWith('pause ') -and $line.Substring(6) -ceq $result.source -and $result.status -eq 'Playing' -and $p.Controls.IsPauseEnabled){
       $result.paused=Await ($n.TryPauseAsync()) ([bool])
     }
   }
 } catch {}
 [Console]::WriteLine(($result | ConvertTo-Json -Compress))
}