//! Local QQ Music feed adapter for the independent ViceRadio station.
use crate::station::{Song,Station};
use std::{io::Read, os::windows::process::CommandExt, path::PathBuf, process::{Child,Command,Stdio}, sync::{Arc,Mutex,OnceLock,atomic::{AtomicBool,AtomicI32,Ordering}}, thread, time::{Duration,Instant}};
use windows::Media::Control::{GlobalSystemMediaTransportControlsSession as Session,GlobalSystemMediaTransportControlsSessionManager as Manager,GlobalSystemMediaTransportControlsSessionPlaybackStatus as Status};
use windows_sys::Win32::{Foundation::{CloseHandle,INVALID_HANDLE_VALUE},System::Diagnostics::ToolHelp::{CreateToolhelp32Snapshot,Process32FirstW,Process32NextW,PROCESSENTRY32W,TH32CS_SNAPPROCESS}};

static SELECTED: AtomicBool = AtomicBool::new(false);
static STOP: AtomicBool = AtomicBool::new(false);
static COMMAND: AtomicI32 = AtomicI32::new(0);
static CHILD: Mutex<Option<Child>> = Mutex::new(None);
static WORKERS: OnceLock<Mutex<Vec<thread::JoinHandle<()>>>> = OnceLock::new();

fn active() -> bool { SELECTED.load(Ordering::Acquire) && !STOP.load(Ordering::Acquire) }

pub fn selection(tuned: bool) {
 if SELECTED.swap(tuned,Ordering::AcqRel)==tuned {return}
 write_state(tuned);
 if !tuned { COMMAND.store(0,Ordering::Release); }
}
pub fn command(v:i32) { if active() {COMMAND.store(v,Ordering::Release);} }

fn write_state(tuned: bool) {
 let Some(path)=std::env::var_os("VODKA_QQ_RADIO_STATE").map(PathBuf::from) else{return};
 if !path.is_absolute() || path.file_name().and_then(|n|n.to_str())!=Some("qqradio-state.json"){return;}
 let payload=format!("{{\"pid\":{},\"tuned\":{}}}\n",std::process::id(),tuned);
 let _=std::fs::write(path,payload.as_bytes());
}
fn qq_pid()->Option<u32>{
 let mut matches=Vec::new();
 unsafe{
  let h=CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS,0);
  if h==INVALID_HANDLE_VALUE {return None}
  let mut p:PROCESSENTRY32W=std::mem::zeroed();
  p.dwSize=std::mem::size_of::<PROCESSENTRY32W>() as u32;
  if Process32FirstW(h,&mut p)!=0{
   loop{
    let n=p.szExeFile.iter().position(|&i|i==0).unwrap_or(p.szExeFile.len());
    if String::from_utf16_lossy(&p.szExeFile[..n]).eq_ignore_ascii_case("QQMusic.exe"){ matches.push((p.th32ProcessID,p.th32ParentProcessID));}
    if Process32NextW(h,&mut p)==0{break;}
   }
  }
  CloseHandle(h);
 }
 let mut roots=matches.iter().filter(|x|!matches.iter().any(|y|y.0==x.1));
 let p=roots.next()?.0;
 if roots.next().is_some(){None}else{Some(p)}
}

fn capture(pid:u32)->Option<std::process::ChildStdout>{
 let h=PathBuf::from(std::env::var_os("QQ_RADIO_CAPTURE_HELPER")?);
 if !h.is_absolute()||h.file_name()?.to_str()? != "loopback.exe"||!h.is_file(){return None}
 let mut guard=CHILD.lock().ok()?;
 if !active(){return None}
 if let Some(mut old)=guard.take(){let _=old.kill(); let _=old.wait();}
 let mut p=Command::new(h).arg(pid.to_string()).stdin(Stdio::null()).stderr(Stdio::null()).stdout(Stdio::piped()).creation_flags(0x0800_0000).spawn().ok()?;
 let stdout=p.stdout.take(); *guard=Some(p);stdout
}
fn kill_child(){
 if let Ok(mut g)=CHILD.lock(){if let Some(mut c)=g.take(){let _=c.kill();let _=c.wait();}}
}

/// Convert 44100Hz signed 16-bit stereo to 48000Hz using a persistent sample phase.
#[derive(Default)]
struct Rate { last:Option<[i32;2]>, phase:i32 }
impl Rate{
 fn block(&mut self,bytes:&[u8])->Vec<i16>{
  let mut result=Vec::with_capacity(bytes.len());
  for p in bytes.chunks_exact(4){
   let frame=[i16::from_le_bytes([p[0],p[1]]) as i32,i16::from_le_bytes([p[2],p[3]]) as i32];
   if let Some(last)=self.last{
    while self.phase<160{
     for ch in 0..2{ result.push(((last[ch]*(160-self.phase)+frame[ch]*self.phase)/160) as i16); }
     self.phase+=147;
    }
    self.phase-=160;
   }
   self.last=Some(frame);
  }
  result
 }
}
fn feed(station:Arc<Station>){
 while !STOP.load(Ordering::Acquire){
  if !active(){kill_child(); thread::sleep(Duration::from_millis(150));continue;}
  let Some(mut stdout)=qq_pid().and_then(capture) else {thread::sleep(Duration::from_millis(700));continue};
  station.feed_begin();
  let mut buf=[0;3528]; let mut rate=Rate::default();
  while active() && stdout.read_exact(&mut buf).is_ok(){
   if !active(){break;}
   let pcm=rate.block(&buf);
   if !pcm.is_empty(){station.feed(&pcm);}
  }
  station.feed_end(); kill_child();
 }
}

fn session(m:&Manager)->windows::core::Result<Option<Session>>{
 let l=m.GetSessions()?;
 for i in 0..l.Size()? {
  let s=l.GetAt(i)?;
  if s.SourceAppUserModelId().map(|x|x.to_string().eq_ignore_ascii_case("Tencent.QQMusic")).unwrap_or(false){return Ok(Some(s));}
 }
 Ok(None)
}
fn ctl(station:Arc<Station>){
 use windows::Win32::System::Com::{CoInitializeEx,CoUninitialize,COINIT_MULTITHREADED};
 if unsafe{CoInitializeEx(None,COINIT_MULTITHREADED)}.is_err(){return}
 let mut manager:Option<Manager>=None;let mut last=(String::new(),String::new());let mut seq=1u32;
 let mut owned=false;let mut was=false;let mut last_try=Instant::now()-Duration::from_secs(10);
 while !STOP.load(Ordering::Acquire){
  let now=active();
  if !now && was {kill_child();}
  if now || (was&&owned){
   if manager.is_none()&&last_try.elapsed()>Duration::from_secs(2){
    last_try=Instant::now(); manager=Manager::RequestAsync().and_then(|a|a.join()).ok();
   }
   if let Some(s)=manager.as_ref().and_then(|m|session(m).ok().flatten()){
    if now{
     let status=s.GetPlaybackInfo().and_then(|i|i.PlaybackStatus()).ok();
     if !was && status==Some(Status::Paused) && s.TryPlayAsync().and_then(|x|x.join()).unwrap_or(false){owned=true;}
     let cmd=COMMAND.swap(0,Ordering::AcqRel);
     if cmd==1{let _=s.TrySkipNextAsync().and_then(|x|x.join());}
     if cmd==-1{let _=s.TrySkipPreviousAsync().and_then(|x|x.join());}
     if let Ok(prop)=s.TryGetMediaPropertiesAsync().and_then(|x|x.join()){
      let title=prop.Title().map(|t|t.to_string().chars().take(120).collect::<String>()).unwrap_or_default();
      let artist=prop.Artist().map(|t|t.to_string().chars().take(120).collect::<String>()).unwrap_or_default();
      if station.fed() && !title.is_empty()&&((title.clone(),artist.clone())!=last || !was){
       seq=seq.wrapping_add(1).max(1);
       let prop=s.GetTimelineProperties().ok();
       let in_samples=|t:i64| -> u64 { (t.max(0) as u64 / 10_000).saturating_mul(48) };
       let pos=prop.as_ref().and_then(|p|p.Position().ok()).map(|p|in_samples(p.Duration)).unwrap_or(0);
       let duration=prop.as_ref().and_then(|p|p.EndTime().ok()).map(|p|in_samples(p.Duration)).unwrap_or(0);
       last=(title.clone(),artist.clone());
       station.feed_song(Song{number:seq,title,artist,offset:pos,length:duration,frames:duration,..Song::default()});
      }
     }
    } else if owned{let _=s.TryPauseAsync().and_then(|x|x.join());owned=false;}
   }
  }
  was=now;
  thread::sleep(Duration::from_millis(if now{200}else{150}));
 }
 if owned {if let Some(s)=manager.as_ref().and_then(|m|session(m).ok().flatten()){let _=s.TryPauseAsync().and_then(|x|x.join());}}
 unsafe {CoUninitialize();}
}

pub fn start(station:Arc<Station>){
 let mut w=WORKERS.get_or_init(||Mutex::new(Vec::new())).lock().unwrap_or_else(|e|e.into_inner());
 if !w.is_empty(){return}
 write_state(false);
 let a=Arc::clone(&station);
 w.push(thread::spawn(move||feed(a)));
 w.push(thread::spawn(move||ctl(station)));
}
pub fn stop(){
 STOP.store(true,Ordering::Release);selection(false);kill_child();
 // The engine shuts down normally; avoid waiting for a COM call under the Windows loader lock.
}

#[cfg(test)]
mod tests{
 use super::Rate;
 #[test] fn stable_continuous_sample_rate(){
  let mut raw=Vec::new();
  for _ in 0..44101{raw.extend_from_slice(&[23,1,55,255]);}
  let mut r=Rate::default();let result:Vec<i16>=raw.chunks(3528).flat_map(|x|r.block(x)).collect();
  assert_eq!(result.len(),96000);
  assert!(result.chunks_exact(2).all(|c|c==[279,-201]));
 }
}
