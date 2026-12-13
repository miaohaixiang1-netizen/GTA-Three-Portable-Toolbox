"""VODKA self-use: follow explicit NetEase radio station state, not audio counters."""
import ctypes as C
import ctypes.wintypes as W
import hashlib, json, logging, re, sys, time
from pathlib import Path
ROOT = Path(__file__).resolve().parent
sys.path.insert(0,str(ROOT))
import os

# Optional bounded audio ownership, only for the exercised VODKA/title layout.
_AUDIO_ASI = '20BB169C9703E1ACFA1FE9E42CF94E7F81E67550182825BA7B358907B2F3232A'
_AUDIO_ENGINES = {
    'DF54127419FCAAF54C6B0981F93BC60A6313253AEFAAAD6590A23542FCB8AD1A',
    'C6B1F6F2188998E192C00C8D6B81FC89740A9C1B21D6251A17195774D1C84BA1',
    'DE1CC8585A9B16AF67B8FE766398EFDAFAB163D0C721EC68001663DDCD69260F',
}
_AUDIO_TITLE = re.compile(rb'game image larp-image-b99f876b74d4a77f\.dll\b.*\bcode of build 1\.0\.2\.1 \(16/16 sites\)(?:\s|$)')
_AUDIO_HEADER = re.compile(rb'image header timestamp 0x6af783d4(?:\s|$)')

def _sha(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f,'sha256').hexdigest().upper()

def audio_allowed(project,image):
    if project.name!='VODKA':
        return False
    expected=project/'mods'/'vi_radio.asi'
    try:
        return (image.resolve().parent==project and expected.resolve().parent==project/'mods'
                and _sha(image) in _AUDIO_ENGINES and _sha(expected)==_AUDIO_ASI)
    except OSError:
        return False

class AudioProof:
    def __init__(self):
        self.reset()
    def reset(self):
        self.marker=False
        self.image=False
        self.header=False
    def feed(self,rows,reset=False):
        if reset:
            self.reset()
        for row in rows:
            if b'vi_radio loaded from' in row:
                self.reset()
                self.marker=True
            if self.marker and _AUDIO_TITLE.search(row):
                self.image=True
            if self.image and _AUDIO_HEADER.search(row):
                self.header=True
            if b'link: thread stopped' in row:
                self.reset()
        return self.marker and self.image and self.header

class Tail:
    def __init__(self, path, history=0, sep=b"\n"):
        self.path, self.history, self.sep = path, history, sep
        self.key, self.offset, self.partial, self.mark = None, 0, b'', b''

    def read(self):
        with self.path.open('rb') as f:
            s = os.fstat(f.fileno())
            key = (s.st_dev, s.st_ino, getattr(s, "st_birthtime_ns", 0))
            first = self.key is None
            gone = not first and (key != self.key or self.offset > s.st_size)
            if not first and not gone and self.mark:
                f.seek(self.offset-len(self.mark))
                gone = f.read(len(self.mark)) != self.mark
            if first or gone:
                self.key, self.partial, self.mark = key, b'', b''
                self.offset = max(0, s.st_size-self.history) if first else 0
            if s.st_size-self.offset > max(self.history, 262144):
                gone, self.partial, self.mark = True, b'', b''
                self.offset = s.st_size-max(self.history, 262144)
            f.seek(self.offset)
            data = f.read(max(self.history, 262144))
            self.offset += len(data)
            if data:
                self.mark = (self.mark+data)[-32:]
            rows = (self.partial+data).split(self.sep)
            self.partial = rows.pop()[-32768:]
            return gone, rows




station = re.compile(rb'\blink:\s+ours=(true|false)\s+radio_on=(true|false)(?:\s|$)')
def station_state(rows, previously=None):
    for row in rows:
        if b'vi_radio loaded from' in row or b'link: thread stopped' in row:
            previously=False
        m=station.search(row)
        if m:
            previously=m[1]==b'true' and m[2]==b'true'
    return previously


class Follow:
    def __init__(self):
        self.owned=False
        self.goal=None
        self.accepted=False
        self.attempts=0
        self.due=0.
    def update(self, want, now, is_visible, send):
        if want != self.goal:
            self.goal, self.accepted, self.attempts, self.due=want,False,0,now
        if self.accepted or now<self.due or self.attempts>=3:
            return
        if not want and not self.owned:
            self.accepted=True; return
        visible=is_visible()
        if visible is None:
            self.due=now+.7
            return
        if visible==want:
            if not want:
                self.owned=False
            self.accepted=True
            return
        self.due=now+1.5
        self.attempts+=1
        if send(want):
            self.owned=want
            self.accepted=True

class WindowControl:
    def __init__(self):
        self.k=C.WinDLL('kernel32', use_last_error=True)
        self.u=C.WinDLL('user32', use_last_error=True)
        self.cb=C.WINFUNCTYPE(W.BOOL,W.HWND,W.LPARAM)
        def sig(obj,name,ret,*args):
            fn=getattr(obj,name)
            fn.restype=ret;fn.argtypes=args
            return fn
        self.open=sig(self.k,'OpenProcess',W.HANDLE,W.DWORD,W.BOOL,W.DWORD)
        self.wait=sig(self.k,'WaitForSingleObject',W.DWORD,W.HANDLE,W.DWORD)
        self.close=sig(self.k,'CloseHandle',W.BOOL,W.HANDLE)
        self.path=sig(self.k,'QueryFullProcessImageNameW',W.BOOL,W.HANDLE,W.DWORD,W.LPWSTR,C.POINTER(W.DWORD))
        self.enum=sig(self.u,'EnumWindows',W.BOOL,self.cb,W.LPARAM)
        self.cls=sig(self.u,'GetClassNameW',C.c_int,W.HWND,W.LPWSTR,C.c_int)
        self.owner=sig(self.u,'GetWindowThreadProcessId',W.DWORD,W.HWND,C.POINTER(W.DWORD))
        self.isvis=sig(self.u,'IsWindowVisible',W.BOOL,W.HWND)
        self.front=sig(self.u,'GetForegroundWindow',W.HWND)
        self.keys=sig(self.u,'GetAsyncKeyState',C.c_short,C.c_int)
        self.key=sig(self.u,'keybd_event',None,W.BYTE,W.BYTE,W.DWORD,C.c_size_t)
        self.reg=sig(self.u,'RegisterHotKey',W.BOOL,W.HWND,C.c_int,W.UINT,W.UINT)
        self.unreg=sig(self.u,'UnregisterHotKey',W.BOOL,W.HWND,C.c_int)
    def pid(self,h):
        pid=W.DWORD()
        if h: self.owner(h,C.byref(pid))
        return pid.value
    def image(self,h):
        text=C.create_unicode_buffer(1024); n=W.DWORD(len(text))
        return Path(text.value) if self.path(h,0,text,C.byref(n)) else None
    def window(self):
        out=[]
        @self.cb
        def each(h,unused):
            name=C.create_unicode_buffer(100)
            self.cls(h,name,len(name))
            if name.value=='DesktopLyrics':
                proc=self.open(0x1000,False,self.pid(h))
                if proc:
                    try:
                        x=self.image(proc)
                        if x and x.name.lower()=='cloudmusic.exe':
                            out.append(h)
                    finally:
                        self.close(proc)
            return True
        self.enum(each,0)
        return out[0] if len(out)==1 else None
    def visible(self):
        h=self.window()
        return bool(self.isvis(h)) if h else None
    def toggle_to(self,want):
        status=self.visible()
        if status is None: return False
        if status==want: return True
        if self.reg(None,915,0x4003,0x44):
            self.unreg(None,915)
            logging.warning('Native NetEase shortcut is not configured')
            return False
        if any(self.keys(k)&0x8000 for k in (0x10,0x11,0x12,0x44,0x5b,0x5c)): return False
        chord=(0x11,0x12,0x44)
        try:
            for k in chord: self.key(k,0,0,0)
            time.sleep(.02)
        finally:
            for k in chord[::-1]: self.key(k,0,2,0)
        for _ in range(12):
            time.sleep(.055)
            if self.visible()==want:
                logging.info('Native NetEase lyrics %s', 'shown' if want else 'hidden')
                return True
        logging.warning('Native NetEase did not confirm shortcut')
        return False

def live_netease_station(ui, process, player_state):
    # The same two fields used by the loaded radio mod. Never writes to the game.
    if not process or not isinstance(player_state, dict):
        return None
    radio=player_state.get('R')
    clone=player_state.get('clone')
    if not all(type(x) is int and 0x10000<=x<0x800000000000 for x in (radio,clone)):
        return None
    if not hasattr(ui,'read_process'):
        ui.read_process=ui.k.ReadProcessMemory
        ui.read_process.argtypes=(W.HANDLE,C.c_void_p,C.c_void_p,C.c_size_t,C.POINTER(C.c_size_t))
        ui.read_process.restype=W.BOOL
    def peek(at,n):
        buf=C.create_string_buffer(n)
        got=C.c_size_t()
        if not ui.read_process(process,at,buf,n,C.byref(got)) or got.value!=n:
            return None
        return int.from_bytes(buf.raw,'little')
    curr=peek(radio+0xf60,8)
    on=peek(radio+0x1000,1)
    return (curr==clone and on==1) if curr is not None and on in (0,1) else None


def run(pid, project):
    project=project.resolve()
    home=ROOT.parents[2].resolve()
    if project not in {(home / f).resolve() for f in ("LARP","DelusionFix/Delusion-2.0","JAXE","VODKA")}: return
    from ctypes import WinDLL, get_last_error
    k=WinDLL('kernel32',use_last_error=True)
    mutex=k.CreateMutexW;mutex.restype=W.HANDLE;mutex.argtypes=[C.c_void_p,W.BOOL,W.LPCWSTR]
    hmutex=mutex(None,False,f'Local\\VODKA-NetEaseNativeLyrics-{pid}')
    if not hmutex or get_last_error()==183:
        if hmutex:
            k.CloseHandle.argtypes=[W.HANDLE]; k.CloseHandle(hmutex)
        return
    ui=WindowControl(); game=ui.open(0x101000,False,pid); controller=Follow()
    vm=None
    media=None
    exited=False
    proof=AudioProof()
    proven=False
    try:
        if not game:return
        image=ui.image(game)
        if not image or project not in image.resolve().parents or not image.name.lower().startswith(('vodka','larp','jaxe')):
            return
        vm=ui.open(0x1010,False,pid) if project.name=='VODKA' else None
        if vm and audio_allowed(project,image):
            try:
                from netease_radio_audio import Media
                media=Media(ROOT/'netease_radio_media.ps1')
            except (ImportError,OSError,KeyError):
                logging.warning('NetEase audio helper unavailable; captions unaffected')
        logging.info('Native NetEase station watcher started')
        log=project/'mods'/'vi_radio.log'; statefile=log.with_name('vi_radio_state.json')
        logtail=Tail(log,131072); selected=False; game_valid=False; last_check=0.; last_pid_ok=False; last_info=None
        while ui.wait(game,0)==0x102:
            now=time.monotonic()
            if now>=last_check:
                try:
                    last_info=json.loads(statefile.read_text('utf-8-sig')) if statefile.stat().st_size<=32768 else None
                    last_pid_ok=isinstance(last_info,dict) and last_info.get('pid')==pid
                except (OSError,ValueError,AttributeError):
                    last_pid_ok=False
                last_check=now+.5
            if last_pid_ok:
                try:
                    reset, rows=logtail.read()
                    selected=station_state(rows,False if reset else selected)
                    proven=proof.feed(rows,reset)
                except OSError:
                    selected=False
                    proven=False
                    proof.reset()
            else:
                if game_valid:
                    logtail=Tail(log,131072)
                    proof.reset()
                proven=False
                selected=False
            game_valid=last_pid_ok
            live=live_netease_station(ui,vm,last_info) if last_pid_ok else None
            if media is not None:
                try:
                    media.tick(now, live if proven else None)
                except Exception:
                    logging.warning('NetEase audio helper stopped; captions unaffected')
                    try: media.close()
                    except Exception: pass
                    media=None
            want=bool((selected if live is None else live) and ui.pid(ui.front())==pid and not (project/'mods'/'netease-native-follow.disabled').is_file() and not (project/'RadioSub'/'netease-native-follow.disabled').is_file())
            controller.update(want,now,ui.visible,ui.toggle_to)
            time.sleep(.15)
        exited=ui.wait(game,0)==0
    finally:
        if media is not None:
            try: media.close(pause_on_exit=bool(exited and proven))
            except Exception: logging.warning('NetEase audio helper shutdown failed')
        if controller.owned:
            for _ in range(3):
                if ui.toggle_to(False): break
                time.sleep(.35)
        if vm:ui.close(vm)
        if game:ui.close(game)
        ui.close(hmutex)

if __name__=='__main__' and len(sys.argv)==3:
    logging.basicConfig(filename=Path(sys.argv[2])/'mods'/'netease-native-follow.log',level=logging.INFO,
                        format='%(asctime)s %(levelname)s %(message)s',encoding='utf-8')
    try: run(int(sys.argv[1]),Path(sys.argv[2]))
    except Exception: logging.exception('Native NetEase station watcher stopped unexpectedly')
