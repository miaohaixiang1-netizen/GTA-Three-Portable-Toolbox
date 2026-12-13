"""Self-use QQ Music native lyric window follows the dedicated QQ radio."""
import ctypes as C
import ctypes.wintypes as W
import json, logging, sys, time
from pathlib import Path
ROOT=Path(__file__).resolve().parent
sys.path.insert(0,str(ROOT.parent/"NetEase.Radio"))
from netease_native_follow import WindowControl, Follow

class QQWindow(WindowControl):
    def __init__(self):
        super().__init__()
        self.hotkey_sent=False
        self.title=self.u.GetWindowTextW
        self.title.argtypes=[W.HWND,W.LPWSTR,C.c_int];self.title.restype=C.c_int
        self.style=self.u.GetWindowLongPtrW
        self.style.argtypes=[W.HWND,C.c_int];self.style.restype=C.c_ssize_t
        self.show=self.u.ShowWindowAsync
        self.show.argtypes=[W.HWND,C.c_int];self.show.restype=W.BOOL
    def window(self):
        out=[]
        @self.cb
        def visit(h,_):
            cl=C.create_unicode_buffer(80);txt=C.create_unicode_buffer(100)
            self.cls(h,cl,len(cl))
            if cl.value!='TXGuiFoundation' or not self.style(h,-20)&8:
                return True
            self.title(h,txt,len(txt))
            if '桌面歌词' not in txt.value and 'desktop lyrics' not in txt.value.casefold():
                return True
            proc=self.open(0x1000,False,self.pid(h))
            if proc:
                try:
                    image=self.image(proc)
                    if image and image.name.lower()=='qqmusic.exe':
                        out.append(h)
                finally:
                    self.close(proc)
            return True
        self.enum(visit,0)
        return out[0] if len(out)==1 else None
    def visible(self):
        h=self.window()
        return bool(h and self.isvis(h))
    def app_running(self):
        found=False
        @self.cb
        def visit(h,_):
            nonlocal found
            cl=C.create_unicode_buffer(80)
            self.cls(h,cl,len(cl))
            if cl.value!='TXGuiFoundation': return True
            proc=self.open(0x1000,False,self.pid(h))
            if proc:
                try:
                    image=self.image(proc)
                    found=bool(image and image.name.lower()=='qqmusic.exe')
                finally:
                    self.close(proc)
            return not found
        self.enum(visit,0)
        return found
    def open_with_hotkey(self):
        if self.hotkey_sent or not self.app_running():
            return False
        # The user confirmed Ctrl+Alt+W in QQ Music settings.
        if self.reg(None,916,0x4003,0x57):
            self.unreg(None,916)
            logging.warning('QQ Music desktop lyrics shortcut not registered')
            return False
        if C.get_last_error()!=1409:
            return False
        chord=(0x11,0x12,0x57)
        if any(self.keys(k)&0x8000 for k in (0x10,0x11,0x12,0x57,0x5b,0x5c)):return False
        self.hotkey_sent=True
        try:
            for k in chord:self.key(k,0,0,0)
            time.sleep(.03)
        finally:
            for k in reversed(chord):self.key(k,0,2,0)
        for _ in range(24):
            time.sleep(.05)
            h=self.window()
            if h and self.isvis(h):
                logging.info('QQ native lyrics shown (Ctrl+Alt+W)')
                return True
        logging.warning('QQ Music did not confirm native lyric window')
        return False
    def toggle_to(self,want):
        h=self.window()
        if not h:return self.open_with_hotkey() if want else True
        if bool(self.isvis(h))==want:return True
        if not self.show(h,4 if want else 0):return False
        for _ in range(9):
            time.sleep(.05)
            if bool(self.isvis(h))==want:
                logging.info('QQ native lyrics %s', 'shown' if want else 'hidden')
                return True
        return False

def run(pid, project):
    project=project.resolve()
    pack=ROOT.parents[2]
    known={(pack/"VODKA").resolve():("vodka.exe","vodka-mvfg.exe","vodka-nr-mvfg.exe"),(pack/"LARP").resolve():("larp.exe","larp-xefg.exe","larp-dlssnr-official.exe"),(pack/"JAXE").resolve():("jaxe.exe",),(pack/"DelusionFix"/"Delusion-2.0").resolve():("larp-qq.exe",)}
    supported=known.get(project)
    if not supported:return
    control=QQWindow()
    game=control.open(0x101000,False,pid)
    if not game:return
    q=Follow()
    path=project/'mods'/'qqradio-state.json'
    try:
        exe=control.image(game)
        if not exe or project not in exe.resolve().parents or exe.name.lower() not in supported:
            return
        logging.info('QQ native lyric watcher started (Ctrl+Alt+W)')
        while control.wait(game,0)==0x102:
            wanted=False
            try:
                if path.stat().st_size<128:
                    x=json.loads(path.read_text('utf-8'))
                    wanted=x.get('pid')==pid and x.get('tuned') is True and control.pid(control.front())==pid
            except (OSError,ValueError,AttributeError):
                pass
            if not wanted:control.hotkey_sent=False
            q.update(wanted,time.monotonic(),control.visible,control.toggle_to)
            time.sleep(.18)
    finally:
        if q.owned:control.toggle_to(False)
        control.close(game)

if __name__=='__main__' and len(sys.argv)==3:
    logging.basicConfig(filename=Path(sys.argv[2])/'mods'/'qq-native-follow.log',encoding='utf-8',level=logging.INFO,format='%(asctime)s %(levelname)s %(message)s')
    try:run(int(sys.argv[1]),Path(sys.argv[2]))
    except Exception:logging.exception('QQ native lyric follower stopped')
