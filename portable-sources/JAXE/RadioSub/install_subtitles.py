"""Install a verified GameSub author archive outside the portable folder."""
import hashlib, os, re, shutil, stat, subprocess, sys, tempfile
from pathlib import Path
from zipfile import ZipFile, BadZipFile

URL = "https://pan.quark.cn/s/fa800162560c?pwd=69Lf"
ARCHIVE = "GameSub-2.2.2-2.2.4-完整包-含数据库-20261206-r2.zip"
DIGEST = "f0713f6efc418483832967ab5cb9bf49c6d0bcd5d786ffd0bc1b77c4c4ef3131"
RECIPE = "1a95e280afefcadf4134599e6294938c0932752dac9031ef05d02e5e6be1586e"
REQUIRED = ("runtime/python.exe","resources.json","radio/tracks.sqlite",
            "npc/fingerprints.sqlite","music/tracks.sqlite","police/unified.tracks.sqlite",
            "police/police-metadata.sqlite")
RESERVED = re.compile(r"(?i)(?:con|prn|aux|nul|com[1-9]|lpt[1-9])(?:\.|$)")

def legacy_location():
    root = Path(os.environ["LOCALAPPDATA"])
    if not root.is_absolute():
        raise ValueError("找不到本地应用数据目录。")
    return root / "JAXE" / "PortableSubtitles" / "GameSub-r2"

def ready(path):
    try:
        return ((path/"prepare-ready.txt").read_text("ascii").strip() == RECIPE
                and all((path/f).is_file() and (path/f).stat().st_size > 0 for f in REQUIRED))
    except (OSError, ValueError):
        return False

def members(z):
    seen = set()
    for i in z.infolist():
        name = i.filename.rstrip("/")
        parts = name.split("/")
        if parts[0] != "GameSub":
            continue # The pinned archive also carries top-level release notes and setup; never unpack them.
        if (any(
                x in ("", ".", "..") or x.endswith((" ", ".")) or RESERVED.match(x)
                or any(c in '<>:"\\|?*' or ord(c) < 32 for c in x) for x in parts)
                or stat.S_ISLNK(i.external_attr >> 16)
                or i.flag_bits & 1 or name.casefold() in seen
                or (len(parts)==1 and not i.is_dir())):
            raise ValueError(f"压缩包含不支持的路径：{name}")
        seen.add(name.casefold())
        yield i, parts

def install(src, dst):
    if src.suffix.lower() != ".zip" or not src.is_file():
        raise ValueError("请拖入夸克下载完成的原始 ZIP，不需要解压。")
    print("正在核对字幕 ZIP，文件较大，请稍候…", flush=True)
    with src.open("rb") as raw:
        if hashlib.file_digest(raw,"sha256").hexdigest() != DIGEST:
            raise ValueError(f"ZIP 与已验证版本不一致，未安装。请下载：{ARCHIVE}")
        dst.parent.mkdir(parents=True,exist_ok=True)
        if dst.is_symlink() or dst.is_junction():
            raise ValueError("字幕安装目录是链接，未更改。")
        if dst.exists():
            if ready(dst):
                print("同一版本字幕已经装好，无需重复安装。")
                return
            raise ValueError(f"安装目录有不完整的文件，请先改名保留后重试：{dst}")
        with ZipFile(raw) as z:
            entries = list(members(z))
            if shutil.disk_usage(dst.parent).free < sum(i.file_size for i,_ in entries) + 5_000_000_000:
                raise ValueError("本地应用数据所在磁盘空间不足。")
            with tempfile.TemporaryDirectory(prefix=".install-gamesub-",dir=dst.parent) as tmp:
                stage = Path(tmp)
                print("正在解压并准备四类字幕资源，请勿关闭窗口…", flush=True)
                for i, parts in entries:
                    target = stage.joinpath(*parts)
                    if i.is_dir():
                        target.mkdir(exist_ok=True,parents=True)
                    else:
                        target.parent.mkdir(exist_ok=True,parents=True)
                        with z.open(i) as inp, target.open("xb") as out:
                            shutil.copyfileobj(inp,out,length=1024*1024)
                root = stage/"GameSub"
                env = os.environ.copy()
                env["PYTHONIOENCODING"] = "utf-8"
                for key in ("PYTHONPATH","PYTHONHOME"):
                    env.pop(key,None)
                subprocess.run([str(root/"runtime/python.exe"),"-B","-m",
                    "gamesub.prepare_resources",str(root)],cwd=root,env=env,check=True)
                if not ready(root):
                    raise ValueError("字幕资源未准备完成，未启用。")
                root.rename(dst)
    print("字幕安装完成。重新启动游戏：F2 设置字幕，F5 开关。", flush=True)

import json, queue, threading, time
from html.parser import HTMLParser
from urllib.request import Request, urlopen, build_opener, ProxyHandler
from contextlib import ExitStack

# Offline copy of GitHub's published asset digests; later releases are queried dynamically.
SPLIT_DB = "Veyra_LocalizationPlus-GameSub-r2-v2.zip"
DB_HASH = "a03d4293af1f8c3b1d9e7a7cf4b41d44967375793ce6c1cff8bdd48b50303816"
PARTS = (
    (1900000000, "56c6e481270c9410bc1d76a15f2bc1e903a6c2ac1f5f1ef3e26e178164f1e9e3"),
    (1712247158, "76ace5e9c85cf56dd35ca108f9ea1e00b3677feb5c08412d34a28cd57b36698b"),
)
PREFIX = "Veyra_LocalizationPlus-"
OFFLINE_ASSETS = {
    PREFIX+"2.2.2-v2-NVIDIA.zip": "0e61f0da2baad63014a04cddb61e0a4a9822bfc334a87f306f36f0321780d07f",
    PREFIX+"2.2.4-v2-NVIDIA.zip": "5271c1b50751c7e1ef5373514affd403e396294963e70fd3259380ea8d18e46e",
    PREFIX+"2.2.2-v2-AMD.zip": "873593e88fe0bf438dc26225566d5668239f322d5d3b4b1f67eca64a9bbd5d40",
    PREFIX+"2.2.4-v2-AMD.zip": "736cc7f4c65865b3b27b22ddd5c5cfd91180603766cd1470ddb6ce74d3639f3f",
}
API = "https://api.github.com/repos/liusihang/Veyra-LocalizationPlus/releases?per_page=12"
PLAYER_STAMP = "toolbox-player-sha256.txt"
RELEASE = "https://github.com/liusihang/Veyra-LocalizationPlus/releases/tag/v2.2.x-LocalizationPlus-v2"
STAMP = "toolbox-v2-ready.txt"
CHANNELS = {"radio","npc","music","police_unified"}
DB_TOP = {"radio","npc","music","police"}
REPO = "/liusihang/Veyra-LocalizationPlus"
SITE = "https://github.com"

def public_html(path):
    req=Request(SITE+path,headers={"User-Agent":"PortableSubtitleToolbox"})
    try:
        with urlopen(req,timeout=10) as response:
            return response.read(2_000_000).decode("utf-8","replace")
    except OSError:
        with build_opener(ProxyHandler({})).open(req,timeout=12) as response:
            return response.read(2_000_000).decode("utf-8","replace")

class AssetDigests(HTMLParser):
    def __init__(self):
        super().__init__()
        self.rows=[]
    def handle_starttag(self,tag,attrs):
        if tag!="clipboard-copy": return
        attrs=dict(attrs)
        name=attrs.get("aria-label") or ""
        sha=attrs.get("value") or ""
        prefix="Copy to clipboard digest for "
        if name.startswith(prefix) and re.fullmatch(r"sha256:[a-f0-9]{64}",sha):
            name=name[len(prefix):]
            if re.fullmatch(r"[A-Za-z0-9._-]+",name):
                self.rows.append((name,None,sha[7:]))

def public_release_rows():
    base=REPO+"/releases/expanded_assets/"
    page=public_html(REPO+"/releases")
    tags=list(dict.fromkeys(re.findall(re.escape(base)+r"([A-Za-z0-9._-]+)",page)))[:5]
    for tag in tags:
        try:
            reader=AssetDigests()
            reader.feed(public_html(base+tag))
            yield reader.rows
        except OSError:
            continue

def release_rows():
    req = Request(API, headers={"User-Agent":"PortableSubtitleToolbox","Accept":"application/vnd.github+json"})
    try:
        try:
            with urlopen(req,timeout=7) as response:
                raw=json.loads(response.read(4_000_000))
        except OSError:
            with build_opener(ProxyHandler({})).open(req,timeout=10) as response:
                raw=json.loads(response.read(4_000_000))
        for release in raw:
            items=[]
            for asset in release.get("assets", []):
                sig=asset.get("digest") or ""
                name=asset.get("name") or ""
                size=asset.get("size")
                if (re.fullmatch(r"[A-Za-z0-9._-]+",name) and re.fullmatch(r"sha256:[a-f0-9]{64}",sig)
                        and isinstance(size,int) and size>0):
                    items.append((name,size,sig[7:]))
            yield items
    except (OSError, ValueError, TypeError):
        try:
            yield from public_release_rows()
        except OSError as exc:
            print(f"暂时无法访问作者发布页核对新包：{exc}",flush=True)

def official_assets():
    result=dict(OFFLINE_ASSETS)
    for rows in release_rows():
        for name,_,sha in rows:
            if name.lower().endswith(".zip"):
                result.setdefault((name,sha),sha)
    return result

def part_name(name):
    m=re.fullmatch(r"(.+\.zip)\.([0-9]{3})",name,re.I)
    return (m[1],int(m[2])) if m and 1 <= int(m[2]) <= 64 else None

def volume_sets():
    yield SPLIT_DB,PARTS
    for rows in release_rows():
        groups={}
        for name,size,sha in rows:
            part=part_name(name)
            if part:
                base,num=part
                groups.setdefault(base,{})[num]=(size,sha)
        for base,pieces in groups.items():
            n=len(pieces)
            if n and set(pieces)==set(range(1,n+1)):
                yield base,tuple(pieces[i] for i in range(1,n+1))

def same_bytes(raw,size,sha,dst=None):
    h=hashlib.sha256()
    while size:
        block=raw.read(min(size,1024*1024))
        if not block:
            return False
        size-=len(block)
        h.update(block)
        if dst is not None:
            dst.write(block)
    return h.hexdigest()==sha

def db_zip(raw):
    with ZipFile(raw) as z:
        files={i.filename for i in z.infolist() if i.file_size and not i.is_dir()}
    raw.seek(0)
    return all(i in files for i in REQUIRED if i.split("/")[0] in DB_TOP)

def db_candidate(path):
    try:
        with path.open("rb") as f: return db_zip(f)
    except (OSError,BadZipFile):
        return False

def pick_db(parent):
    names={}
    for item in parent.iterdir():
        if not item.is_file(): continue
        part=part_name(item.name)
        if part:
            names.setdefault(part[0].casefold(),item)
        elif item.suffix.casefold()==".zip" and db_candidate(item):
            names[item.name.casefold()]=item
    if not names:
        raise ValueError("同目录未找到完整四库 ZIP 或四库分卷。请把作者发布的播放器和四库放到同一文件夹。")
    if len(names)!=1:
        raise ValueError("检测到多套四库，请直接选要装的四库 ZIP 或它的任意一卷。")
    return next(iter(names.values()))

def verify_db(path,handles,stage):
    source_names=[path.name]
    part=part_name(path.name)
    if part:
        base=part[0]
        dest=handles.enter_context((stage/"combined.zip").open("w+b"))
        errors=[]
        tried=set()
        for published,pieces in volume_sets():
            if published.casefold()!=base.casefold() or pieces in tried:
                continue
            tried.add(pieces)
            try:
                dest.seek(0)
                dest.truncate()
                verified_names=[]
                for num,(size,sha) in enumerate(pieces,1):
                    f=path.parent/f"{base}.{num:03d}"
                    if not f.is_file() or (size is not None and f.stat().st_size!=size):
                        raise ValueError(f"缺少完整分卷：{f.name}")
                    with f.open("rb") as inp:
                        if not same_bytes(inp,f.stat().st_size if size is None else size,sha,dest) or inp.read(1):
                            raise ValueError(f"分卷校验未通过：{f.name}")
                    verified_names.append(f.name)
                dsig=digest(dest)
                if published==SPLIT_DB and pieces==PARTS and dsig!=DB_HASH:
                    raise ValueError("四库合卷校验未通过。")
                source_names=verified_names
                break
            except ValueError as error:
                errors.append(str(error))
        else:
            raise ValueError("；".join(dict.fromkeys(errors)) if errors else "没有找到作者发布的分卷清单，未安装。")
    else:
        dest=handles.enter_context(path.open("rb"))
        dsig=digest(dest)
        if dsig!=DB_HASH and dsig not in official_assets().values():
            size=path.stat().st_size
            matched=False
            for _,pieces in volume_sets():
                if any(row[0] is None for row in pieces) or sum(row[0] for row in pieces)!=size:
                    continue
                dest.seek(0)
                if all(same_bytes(dest,n,h) for n,h in pieces) and not dest.read(1):
                    matched=True
                    break
            if not matched:
                raise ValueError("未找到匹配的作者四库校验值，或文件不完整，未安装。")
    dest.seek(0)
    if not db_zip(dest):
        raise ValueError("这是更新包或新数据库布局，未识别出全部四库，旧字幕未动。")
    return dest,dsig,source_names

def verified_player(raw, signature, assets):
    with ZipFile(raw) as archive:
        files={entry.filename for entry in archive.infolist() if entry.file_size and not entry.is_dir()}
        missing={"GameSub/runtime/python.exe","GameSub/resources.json"}-files
        if missing:
            raise ValueError("该包不是完整播放器，缺少独立字幕组件："+", ".join(sorted(missing)))
    if signature not in assets.values():
        assets = official_assets()
    if signature not in assets.values():
        raise ValueError(f"没有找到与该播放器匹配的作者 SHA-256，未运行压缩包内的组件。\n{RELEASE}")
    raw.seek(0)


def v2_ready(path):
    try:
        return (not path.is_symlink() and not path.is_junction()
                and re.fullmatch(r"[a-f0-9]{64}",(path/STAMP).read_text("ascii").strip()) is not None
                and (path/STAMP).read_text("ascii")==(path/"prepare-ready.txt").read_text("ascii")
                and all((path/f).is_file() and (path/f).stat().st_size > 0 for f in REQUIRED))
    except (OSError, ValueError):
        return False

def digest(raw):
    raw.seek(0)
    h=hashlib.file_digest(raw,"sha256").hexdigest()
    raw.seek(0)
    return h

def print_source_names(player_name, db_names):
    def clean(s):
        return "".join(c if c.isprintable() else "?" for c in s)
    print(f"本次字幕播放器包：{clean(player_name)}",flush=True)
    print("本次字幕数据库包："+"、".join(clean(n) for n in db_names),flush=True)

def v2_inputs(selected,sig,handles,stage):
    parent=selected.parent
    is_db=part_name(selected.name) is not None or db_candidate(selected)
    if not is_db:
        player_path=selected
        player=handles.enter_context(player_path.open("rb"))
        player_sig=digest(player)
        if player_sig!=sig:
            raise ValueError("播放器在校验后有变化。")
        verified_player(player,player_sig,OFFLINE_ASSETS)
        db_path=pick_db(parent)
    else:
        db_path=selected
        nearby=[]
        for path in parent.iterdir():
            if not path.is_file() or path.suffix.casefold()!=".zip": continue
            try:
                with ZipFile(path) as z:
                    z.getinfo("GameSub/runtime/python.exe")
                    z.getinfo("GameSub/resources.json")
                nearby.append(path)
            except (OSError,KeyError,BadZipFile): pass
        if not nearby:
            raise ValueError("还缺作者发布的播放器 ZIP；把播放器和四库放在同一处。")
        if len(nearby)>1:
            raise ValueError("同目录有多个播放器，请把所选播放器和所选四库放到一个单独目录。")
        player_path=nearby[0]
        player=handles.enter_context(player_path.open("rb"))
        player_sig=digest(player)
        verified_player(player,player_sig,OFFLINE_ASSETS)
    print("正在校验四库文件或分卷…",flush=True)
    db,db_sig,db_names=verify_db(db_path,handles,stage)
    print_source_names(player_path.name,db_names)
    return player,db,player_sig,db_sig

def extract_v2(archive,root,data):
    seen=set()
    for item in archive.infolist():
        name=item.filename.rstrip("/")
        parts=name.split("/")
        if not data:
            if parts[0]!="GameSub":
                continue
            parts=parts[1:]
            if not parts:
                if not item.is_dir():
                    raise ValueError("播放器 GameSub 路径异常。")
                continue
            if parts[0] in DB_TOP or parts[0] in (STAMP,PLAYER_STAMP,"prepare-ready.txt","prepare-needed.txt"):
                continue
        if (not parts or (data and parts[0] not in DB_TOP)
                or stat.S_ISLNK(item.external_attr >> 16) or item.flag_bits&1
                or any(x in ("",".","..") or x.endswith((" ",".")) or RESERVED.match(x)
                       or any(c in '<>:"\\|?*' or ord(c)<32 for c in x) for x in parts)):
            raise ValueError(f"不支持的字幕路径：{name}")
        key="/".join(parts).casefold()
        if key in seen:
            raise ValueError(f"字幕路径重复：{name}")
        seen.add(key)
        dest=root.joinpath(*parts)
        if item.is_dir():
            dest.mkdir(parents=True,exist_ok=True)
        else:
            dest.parent.mkdir(parents=True,exist_ok=True)
            with archive.open(item) as inp,dest.open("xb") as out:
                shutil.copyfileobj(inp,out,length=1024*1024)

def probe(root):
    # The toolbox's embedded Python deliberately excludes the script folder.
    # Use only the validated staged runtime; no overlay module is needed here.
    argv = [str(root/"runtime/python.exe"), "-B", "-m", "gamesub", "--resources",
            str(root/"resources.json"), "--language", "zh-Hans", "veyra-worker"]
    env = dict(os.environ, GAMESUB_OBS_PORT="0", PYTHONIOENCODING="utf-8",
               OMP_NUM_THREADS="1", OPENBLAS_NUM_THREADS="1", MKL_NUM_THREADS="1",
               NUMBA_NUM_THREADS="2")
    for key in ("PYTHONPATH","PYTHONHOME"):
        env.pop(key,None)
    with tempfile.TemporaryFile() as err:
        p=subprocess.Popen(argv,cwd=root,env=env,stdin=subprocess.PIPE,
                           stdout=subprocess.PIPE,stderr=err)
        try:
            results=queue.Queue(maxsize=64)
            def read():
                for line in p.stdout:
                    try:
                        results.put_nowait(line)
                    except queue.Full:
                        break
            thread=threading.Thread(target=read,daemon=True)
            thread.start()
            live=healthy=False
            until=time.monotonic()+180
            while time.monotonic()<until:
                try:
                    event=json.loads(results.get(timeout=1))
                except queue.Empty:
                    if p.poll() is not None:
                        break
                    continue
                except (ValueError,UnicodeError):
                    continue
                if event.get("event")=="ready":
                    live=CHANNELS<=set(event.get("channels",[]))
                if event.get("event")=="resource_status":
                    healthy=event.get("loaded")==len(CHANNELS) and not event.get("issues")
                    if event.get("issues"):
                        raise ValueError(f"新版后端未加载四库：{event['issues']}")
                if live and healthy:
                    return
                if event.get("event")=="error":
                    raise ValueError(f"字幕后端报错：{event.get('message')}")
            err.seek(0,2)
            err.seek(max(0,err.tell()-1500))
            raise ValueError("新版字幕后端没有通过四库兼容检查。"+err.read().decode("utf-8","replace"))
        finally:
            if p.poll() is None:
                p.kill()
            p.wait(timeout=10)
            p.stdin.close()
            thread.join(timeout=2)
            p.stdout.close()

def v2_install(selected,dst,sig):
    installed=v2_ready(dst)
    if (dst.exists() or dst.is_symlink() or dst.is_junction()) and not installed:
        raise ValueError("新版字幕目标目录异常或已损坏，未更改。")
    dst.parent.mkdir(parents=True,exist_ok=True)
    if shutil.disk_usage(dst.parent).free < 15_000_000_000:
        raise ValueError("字幕盘空间不足，请预留至少 15 GB。")
    with tempfile.TemporaryDirectory(prefix=".install-gamesub-v2-",dir=dst.parent) as tmp:
        stage=Path(tmp)
        with ExitStack() as handles:
            player,db,player_sig,db_sig=v2_inputs(selected,sig,handles,stage)
            stamp=dst/PLAYER_STAMP
            if installed and stamp.is_file() and stamp.read_text("ascii").strip()==player_sig and (dst/STAMP).read_text("ascii").strip()==db_sig:
                print("所选字幕组件已经装好，无需重复安装。",flush=True)
                return
            root=stage/"payload"
            root.mkdir()
            with ZipFile(player) as zp, ZipFile(db) as zd:
                expanded=sum(i.file_size for i in zp.infolist() if i.filename.startswith("GameSub/"))+sum(i.file_size for i in zd.infolist())
                if shutil.disk_usage(dst.parent).free < expanded + 1_000_000_000:
                    raise ValueError("字幕盘空间不足，未解压。")
                print("校验通过。正在解压匹配的运行组件和四库…",flush=True)
                extract_v2(zp,root,False)
                extract_v2(zd,root,True)
            if not all((root/f).is_file() and (root/f).stat().st_size > 0 for f in REQUIRED):
                raise ValueError("新版包缺少字幕运行组件或识别数据库。")
            print("正在验证新版后端能否加载电台、歌词、NPC、警频四库…",flush=True)
            probe(root)
            (root/STAMP).write_text(db_sig,encoding="ascii")
            (root/"prepare-ready.txt").write_text(db_sig,encoding="ascii")
            (root/PLAYER_STAMP).write_text(player_sig,encoding="ascii")
            if installed:
                previous=stage/"previous"
                dst.rename(previous)
                try:
                    root.rename(dst)
                except BaseException:
                    previous.rename(dst)
                    raise
            else:
                root.rename(dst)
    print("字幕组件及四库校验通过。重启 JAXE 后叠层会尝试接入；请在游戏中确认实际显示。",flush=True)


FOUR_RE = re.compile(r"^LocalizationPlus-Database-(Radio|Music|NPC|Police)-(.+)\.zip$", re.I)

def four_group(selected):
    found={}
    for p in selected.parent.iterdir():
        m=FOUR_RE.fullmatch(p.name)
        if m and p.is_file():
            found.setdefault(m.group(2).casefold(),{})[m.group(1).casefold()]=p
    chosen=FOUR_RE.fullmatch(selected.name)
    if chosen:
        date=chosen.group(2).casefold()
    elif len(found)==1:
        date=next(iter(found))
    elif not found:
        return None
    else:
        raise ValueError("同一目录有多组四库，请直接拖入目标版本的任一数据库 ZIP。")
    group=found[date]
    missing={'radio','music','npc','police'}-set(group)
    if missing:
        raise ValueError("四库不完整，缺少："+", ".join(sorted(missing)))
    return [group[k] for k in ('radio','music','npc','police')]

def four_install(selected, paths, dst):
    installed=v2_ready(dst)
    if (dst.exists() or dst.is_symlink() or dst.is_junction()) and not installed:
        raise ValueError('现有字幕目录异常，未改动。')
    dst.parent.mkdir(parents=True,exist_ok=True)
    if shutil.disk_usage(dst.parent).free < 15_000_000_000:
        raise ValueError('字幕盘空间不足，请预留至少 15 GB。')
    players=[]
    for p in selected.parent.iterdir():
        if not p.is_file() or p.suffix.lower()!='.zip' or FOUR_RE.fullmatch(p.name): continue
        try:
            with ZipFile(p) as z:
                if {'GameSub/runtime/python.exe','GameSub/resources.json'} <= set(z.namelist()): players.append(p)
        except (OSError,BadZipFile): continue
    if selected in players: player=selected
    elif len(players)==1: player=players[0]
    elif len(players)>1: raise ValueError('发现多个播放器，请直接拖入所选播放器，或仅保留一个。')
    elif installed: player=None
    else: raise ValueError('首次安装还需要播放器 ZIP，请放在四库同一文件夹。')
    print('正在检查并解压四库，时间较长，请勿关闭。',flush=True)
    with tempfile.TemporaryDirectory(prefix='.install-four-db-',dir=dst.parent) as temp:
        stage=Path(temp); target=stage/'payload'; target.mkdir()
        if player:
            with player.open('rb') as f:
                player_sig=digest(f)
                with ZipFile(f) as z: extract_v2(z,target,False)
        else:
            player_sig=(dst/PLAYER_STAMP).read_text('ascii').strip()
            def ignore(_,names):
                return set(names)&(DB_TOP|{'.distribution',STAMP,PLAYER_STAMP,'prepare-ready.txt','prepare-needed.txt','resources.json'})
            shutil.copytree(dst,target,dirs_exist_ok=True,ignore=ignore,symlinks=False)
        hashes=[]; names=set()
        for p in paths:
            with p.open('rb') as raw:
                hashes.append(digest(raw))
                with ZipFile(raw) as z:
                    for item,parts in members(z):
                        if len(parts)<2: continue
                        relative=parts[1:]; key='/'.join(relative).casefold()
                        if not item.is_dir() and key in names: raise ValueError('四库文件重复：'+key)
                        if not item.is_dir(): names.add(key)
                        dest=target.joinpath(*relative)
                        if item.is_dir(): dest.mkdir(parents=True,exist_ok=True); continue
                        dest.parent.mkdir(parents=True,exist_ok=True)
                        with z.open(item) as inp, dest.open('wb') as out: shutil.copyfileobj(inp,out,1024*1024)
        if not (target/'.distribution').is_dir() or not (target/'resources.json').is_file():
            raise ValueError('四库缺少还原清单或配置，旧字幕未改动。')
        env=os.environ.copy();env['PYTHONIOENCODING']='utf-8'
        for key in ('PYTHONPATH','PYTHONHOME'): env.pop(key,None)
        print('正在还原字幕资源并验证四库…',flush=True)
        subprocess.run([str(target/'runtime/python.exe'),'-B','-m','gamesub.prepare_resources',str(target)],cwd=target,env=env,check=True)
        if not all((target/f).is_file() and (target/f).stat().st_size>0 for f in REQUIRED):
            raise ValueError('四库还原后缺少必要文件，旧字幕未改动。')
        probe(target)
        sig=hashlib.sha256(''.join(hashes).encode('ascii')).hexdigest()
        (target/STAMP).write_text(sig,encoding='ascii')
        (target/'prepare-ready.txt').write_text(sig,encoding='ascii')
        (target/PLAYER_STAMP).write_text(player_sig,encoding='ascii')
        if installed:
            previous=stage/'previous';dst.rename(previous)
            try: target.rename(dst)
            except BaseException: previous.rename(dst);raise
        else: target.rename(dst)
    print('字幕安装完成，请重启游戏。',flush=True)


def choose_install(src):
    part=part_name(src.name)
    if not src.is_file() or (src.suffix.lower()!=".zip" and part is None):
        raise ValueError("请选择下载完成的原始 ZIP 或字幕分卷。")
    old=legacy_location()
    four=None if part or db_candidate(src) else four_group(src)
    if four:
        return four_install(src,four,old.with_name("GameSub-v2"))
    if part:
        return v2_install(src,old.with_name("GameSub-v2"),None)
    print("正在识别字幕包并核对 SHA-256，请稍候…",flush=True)
    with src.open("rb") as raw:
        sig=digest(raw)
    if sig==DIGEST:
        print_source_names(src.name,[src.name+"（播放器与数据库合包）"])
        return install(src,old)
    return v2_install(src,old.with_name("GameSub-v2"),sig)

def location():
    old=legacy_location()
    new=old.with_name("GameSub-v2")
    return new if v2_ready(new) else old


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8",errors="replace")
    try:
        if len(sys.argv)==2:
            name=sys.argv[1]
        elif len(sys.argv)==1:
            print(f"作者发布页：{RELEASE}\n可选择旧完整包、新版四库 ZIP 或分卷。")
            name=input("把下载好的 ZIP 拖到此窗口，按回车（空白退出）：")
        else:
            raise ValueError("请一次只拖入一个字幕 ZIP。")
        if name.strip():
            choose_install(Path(name.strip().strip('"')))
    except (OSError,ValueError,BadZipFile,subprocess.CalledProcessError) as e:
        print(f"字幕未安装：{e}",flush=True)
        sys.exit(1)