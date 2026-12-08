"""Offline manual LARP replacement used by the portable launcher."""
import csv
import ctypes
import hashlib
import mmap
import os
from pathlib import Path
import re
import shutil
import struct
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parent
LIMIT = 256 * 1024**2

def digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()

def verify_larp(path, original_name):
    if Path(original_name).suffix.casefold() != ".exe" or not path.is_file() or not 256 <= path.stat().st_size <= LIMIT:
        raise ValueError("请选择已解压的 DelusionFix EXE（不要拖 ZIP 或文件夹）。")
    with path.open("rb") as f, mmap.mmap(f.fileno(), 0, access=mmap.ACCESS_READ) as data:
        offset, = struct.unpack_from("<I", data, 0x3c)
        if data[:2] != b"MZ" or offset < 64 or offset+26 > len(data) or data[offset:offset+4] != b"PE\0\0":
            raise ValueError("这不是有效的 Windows EXE。")
        machine, = struct.unpack_from("<H", data, offset+4)
        flags, optional = struct.unpack_from("<HH", data, offset+22)
        if machine != 0x8664 or not flags & 2 or flags & 0x2000 or optional != 0x20b:
            raise ValueError("请选择 LARP 的 Windows x64 EXE，不是 DLL 或其他平台版本。")
        name = Path(original_name).stem.casefold()
        named = re.search(r"(?<![a-z])larp(?![a-z])",name) is not None
        markers = (b"LARP_PIPELINE", b"LARP_PROMPTS", b"LARP_CONTROLS", b"larp.exe", b"larp-gpu", b"larp_gpu")
        matched = sum(data.find(key)>=0 for key in markers)
        if not (named or matched >= 2):
            raise ValueError("文件名和程序标记都无法识别为 LARP；请拖原包里的 larp.exe。")

def process_image(pid):
    from ctypes import wintypes
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.OpenProcess.argtypes = (wintypes.DWORD, wintypes.BOOL, wintypes.DWORD)
    kernel.OpenProcess.restype = wintypes.HANDLE
    kernel.QueryFullProcessImageNameW.argtypes = (
        wintypes.HANDLE, wintypes.DWORD, wintypes.LPWSTR, ctypes.POINTER(wintypes.DWORD)
    )
    kernel.QueryFullProcessImageNameW.restype = wintypes.BOOL
    kernel.CloseHandle.argtypes = (wintypes.HANDLE,)
    kernel.CloseHandle.restype = wintypes.BOOL
    handle = kernel.OpenProcess(0x1000, False, pid)
    if not handle:
        return None
    try:
        buf = ctypes.create_unicode_buffer(32768)
        size = wintypes.DWORD(len(buf))
        return Path(buf.value) if kernel.QueryFullProcessImageNameW(handle, 0, buf, ctypes.byref(size)) else None
    finally:
        kernel.CloseHandle(handle)

def idle(active):
    exe = Path(os.environ["SystemRoot"]) / "System32" / "tasklist.exe"
    try:
        report = subprocess.run([str(exe), "/FI", "IMAGENAME eq larp.exe", "/FO", "CSV", "/NH"],
                                check=True, capture_output=True, timeout=8,
                                creationflags=subprocess.CREATE_NO_WINDOW)
    except (OSError, subprocess.SubprocessError):
        return  # The actual atomic replacement still enforces Windows file locks.
    for row in csv.reader(report.stdout.decode("utf-8", "replace").splitlines()):
        if len(row) < 2 or row[0].strip().casefold() != "larp.exe" or not row[1].strip().isascii() or not row[1].strip().isdigit():
            continue
        pid = int(row[1])
        running = process_image(pid)
        if running is None:
            continue
        try:
            matches = os.path.samefile(active, running)
        except OSError:
            matches = os.path.normcase(os.path.abspath(active)) == os.path.normcase(os.path.abspath(running))
        if matches:
            raise ValueError(f"这份便携包正在运行或预热（PID {pid}）：{active}。请正常退出后再更新。")

def replace_active(new, active):
    try:
        os.replace(new, active)
    except OSError as exc:
        code = getattr(exc, "winerror", None)
        if code in (32, 33, 1224):
            raise ValueError(f"目标 EXE 被其他程序占用（Windows 错误 {code}）：{active}。当前 EXE 未替换。") from exc
        if code == 5:
            raise ValueError(f"Windows 拒绝替换目标 EXE（错误 5）：{active}。请检查该文件是否被占用、为只读，或目录是否可写。当前 EXE 未替换。") from exc
        raise

def plain(path):
    if path.is_symlink() or getattr(path.stat(follow_symlinks=False),"st_file_attributes",0)&1024:
        raise ValueError("目录或 EXE 是链接，未替换。")

KNOWN_BUILDS = {
    "5e8d0a4b2525880b3f59831001c5493f41149710c1e1a91162062453f14af25d": ("DelusionFix v1.7.2", "Windows NVIDIA 上游发布版", "342f53d82434ba49cef5d1f5ce9ba8ab05092204"),
    "fcb013259f2cbca8ff0761cc1b6833c7761df1216e85954b3e401f07478a1f2d":
        ("DelusionFix v1.7.1", "Windows NVIDIA 上游发布版", "ea618070c76972e1a82499a7cff1d085b256348e"),
    "3d974c8cfb808e4542a45f7091eafc9561541217df9142e254c6a843718615cd":
        ("DelusionFix v1.7.0", "Windows NVIDIA 上游发布版", "0f3a23c"),
    "059d87aea6f4af288017eb22ea536ea2d0f246652bfe246a9341183677895296":
        ("DelusionFix v1.6.0 8GB", "Windows NVIDIA 上游发布版", "1aa6a9f8e65bcebf7a19d6f239d749af8185c49a"),
    "b3cba7b123711ccf2f83a645672c425557b4bf23581136265ffda15e9290cc62":
        ("v1.2.1", "Windows NVIDIA 便携自编译", "2d63cd79"),
    "2d5aab6be6af16e9c6c86c825620a9f0a4419eed908ec9e3626fed11199ef492":
        ("v1.2.2", "Windows NVIDIA 便携自编译", "3a4c0c7829b8d07d7fb9cdcdf45763f685686468"),
    "992b746e02ed29ac90e1a77a85eea6949b4ff198c163a694ed7e329a00ac6278":
        ("v1.2.2", "Windows NVIDIA 上游发布版", "3a4c0c7829b8d07d7fb9cdcdf45763f685686468"),
}

# Only builds validated against this DelusionFix shader/runtime base.
COMPATIBLE_EXES = {
    "059d87aea6f4af288017eb22ea536ea2d0f246652bfe246a9341183677895296",
}

D170 = "3d974c8cfb808e4542a45f7091eafc9561541217df9142e254c6a843718615cd"
D171 = "fcb013259f2cbca8ff0761cc1b6833c7761df1216e85954b3e401f07478a1f2d"
D172 = "5e8d0a4b2525880b3f59831001c5493f41149710c1e1a91162062453f14af25d"
# v1.7.2 official 8GB ZIP uses the same 239 companion-file hashes.
# SHA-256: 1caeeb55a6e56735c929eb5b12b32c18b336ccf4edcae8bff55d5a662e9dd0d7
# The official 1.7.1 8GB runtime shares these 239 companion-file digests with 1.7.0.
# 1.7.1 official DelusionFix8GB.zip SHA-256: 34854bd7544ecc401479d7fef6d6c2a0f9f69620f6fd792557f9f483fff5c0a1
# SHA-256 of 1.7.0 official DelusionFix8GB.zip:
# b8388e8f5dda2237032ec720ac57306459136d63aa2a8ee0e075a5df98e414ac
# Only the runtime entries used by the toolbox; upstream launch scripts are not imported.
D170_COMPANIONS = {
    'bin/shader-replace/002e93a6cc2aa355.compute.dxil': '8fec1c22fb5e58b736508f5b041fe92e32022ad70eaf0790fe6beeaf5baaf10f',
    'bin/shader-replace/002e93a6cc2aa355.compute.interface': '1d48092f7ddacfac7162f30d7f12e4801a52840c5072d732af0931e748c80908',
    'bin/shader-replace/002e93a6cc2aa355.compute.views': '7126f85a9f064e7dccc50e3bb2ebbce23331ecee544da7cb6b2c5ff1f0e739bb',
    'bin/shader-replace/02737aba304c298a.compute.dxil': 'fdcffe67a6dfac9755c519117a71ee8d475e7cd14bb1b2c2489835e48ff828be',
    'bin/shader-replace/02737aba304c298a.compute.views': '877c95c95cdf63b96a6f7a9369f70e439598fe886a46930c163bd4e344c05c1c',
    'bin/shader-replace/07c93bfb77fecebb.compute.dxil': '679b65af39f144c259d7e61415c092c08139fa9cd8f7380b78617354d4641710',
    'bin/shader-replace/07c93bfb77fecebb.compute.interface': 'f075e8bae00fd0f80d636bb15bf5c68c0ea430870de2efdfc5ce2fcf6fff67c3',
    'bin/shader-replace/07c93bfb77fecebb.compute.views': '73129455323847d38a3d3d6e7b79b5e841417beaf42933924bacb4298f336391',
    'bin/shader-replace/07fb4c723c4241ed.compute.dxil': '1505fe197caef1873fae9b52e23aa853e5def43d8a8632e3e6db5d2f61fde71a',
    'bin/shader-replace/0873f80dd84a3c5c.compute.dxil': 'f2ba444b5d973ab05e8972cc229e8b9ad9bf230060c05a197de49faba8d5e509',
    'bin/shader-replace/0873f80dd84a3c5c.compute.views': '3d6eeba8a1ab25a37a93877f12d2abe8bf2e5465a24ad2bb7d787597a8197656',
    'bin/shader-replace/08e50a381bf0a55d.compute.dxil': '7b2a7ce85fab51af1c9ee3f438d7a818ac0d947462bf1999e564464fdd637c17',
    'bin/shader-replace/08e50a381bf0a55d.compute.views': 'bffc79f1ff487e6dc688aed8c5eec8148b18389bd6a3385b14e075730956fb8a',
    'bin/shader-replace/0e64f14fae060d04.compute.dxil': '868147ee9e08e2494f4868aecb3ccad48267ab36e3b790013926a086a5945711',
    'bin/shader-replace/0e64f14fae060d04.compute.interface': '6c1730e02e084751a8e948605ee01fc74906234b8651b189ded108857b2e9f09',
    'bin/shader-replace/0e64f14fae060d04.compute.views': '5312edea3305fcc21165bee3dec7f9f8ace21897573f022766e16e78ec945c15',
    'bin/shader-replace/0f9382de73901605.compute.dxil': '87fcc1609a80e5466c78b050fce509120496f50b0a9152604ba582b6d78eaf22',
    'bin/shader-replace/0f9382de73901605.compute.views': 'fc87b032423b103b21b45605e9016f95818075f9f88d8a8988c86debd7abd273',
    'bin/shader-replace/0fa0a1fcb90a8d21.compute.dxil': 'ae48644c1dfbc467fe071b58ac875d6a4e2786164c84785c47c79567025c7049',
    'bin/shader-replace/0fa0a1fcb90a8d21.compute.views': 'b53ca1d46d93935af99bc2546eb26e808c3d7d531e00f7fda4f7da682762cdfb',
    'bin/shader-replace/1250dc0656b3c091.compute.dxil': '64068d17982e8946054e580056ef167cea9840aecb39d98f924a8ade7b694479',
    'bin/shader-replace/1250dc0656b3c091.compute.views': '2f3cfc3457fca89e447a4d5699b0f5c7e7948cc7f3088dea93697047c05056fd',
    'bin/shader-replace/136986812880cead.compute.dxil': 'e3d988fdb60fa3919245ba6f968bd2785386c59a1a5d6d172ea5d320b5b42b51',
    'bin/shader-replace/17829ac71aab4e8d.compute.dxil': '2bf70088e40e0ee83161208b07661d3869d23d12f8b5a7e38eb78591e01b7fb1',
    'bin/shader-replace/17829ac71aab4e8d.compute.views': '7bb487730bb950575d38746ffb8f4e572831a30d0ed40f514c53f6cac51c47b3',
    'bin/shader-replace/191ecaed66eea3b1.compute.dxil': '2288ca1966c691ecb78ced15937126e1823815abbbf02cb6320328cebd3076ea',
    'bin/shader-replace/1f1fbd86759b3da2.compute.dxil': 'd5a5433fe694fcf4ae3f7c2b6a9aab7e4c827e7aa9e7438ec89af11b20fb914f',
    'bin/shader-replace/221925bf9ed4e06e.compute.dxil': '8f0b32a90b911b02ff49ba2bd648df0f0d90ac39a0351642694e46e1f3a3332a',
    'bin/shader-replace/221925bf9ed4e06e.compute.views': '2a0ecaa86cd4df8c4137b1324b4a79e250f4e1b2e5676fff6e16de41ccbbac05',
    'bin/shader-replace/22f3f0f74693bff9.compute.dxil': '90e93c11c11f21ac827e0ad502bc6d63d33f648e8b2cf68f0c88d68ca4b17ce7',
    'bin/shader-replace/22f3f0f74693bff9.compute.views': 'e45bc155913b06ad959604772748922894ed611a430f1bec46feeef4ca81eccf',
    'bin/shader-replace/2561af9577c47289.compute.dxil': '2b2144a46ffd536f288755d332279e9993db13b7069d1c43dccbfabd9aa756bf',
    'bin/shader-replace/306e8053bb5c7b83.compute.dxil': '439edff20a115057d25bada8a22cc8fd1c364fb417ce792202d0833ac31935af',
    'bin/shader-replace/306e8053bb5c7b83.compute.views': 'f3ad218639a6aad1a8110a4f27006ce13f083bad981818e0b0377a8d49ab2b23',
    'bin/shader-replace/32ed072b9f845048.compute.dxil': '546e66081125acbd569dee55e1989b2f7ea845115e2bda7e6f0125fc26a1a760',
    'bin/shader-replace/32ed072b9f845048.compute.views': 'd913c2d182243a86697638bccffd4e40758be4360444768a9152bdd06361fd06',
    'bin/shader-replace/3592426e3e9142d8.compute.dxil': 'a8d1ae920ee31f5b7d48bd4dedd910fcd7fd13f21dffbbffaac4f250395b3c2e',
    'bin/shader-replace/3592426e3e9142d8.compute.views': 'ef51106a7e4d434224cbc6ca94d441c1a76a22c0bbd2acdf470e68788b80bc46',
    'bin/shader-replace/36f04a4ed0ad1d9b.compute.dxil': '23f1ab90cfad566a0a21b3fa89d249c3001c9776bc64ffc73e013834aa0c21a0',
    'bin/shader-replace/36f04a4ed0ad1d9b.compute.views': '7d23429092f44a34548ea7896c60b10db63a38acf41884b1f19c1b79c105e2cf',
    'bin/shader-replace/381ef16494cc782d.compute.dxil': '5bab187ad923cc419d4d391ccf39fa576e3bf082a74675957a0d1f3efe762713',
    'bin/shader-replace/381ef16494cc782d.compute.views': 'e0587003be55432308f06ff4043d1c93174446c5938a08c7932a9a1da9b3e260',
    'bin/shader-replace/3adb6fc86da11a5b.compute.dxil': '98385efd9f9e6697679dc52838ebb77102347a94c271051871da9e6eea559c73',
    'bin/shader-replace/3adb6fc86da11a5b.compute.views': '38ea977e8549d83e71b7aabacd7689a621fb180e33ca112d311fd536112090b3',
    'bin/shader-replace/3d121c93c7f9a057.compute.dxil': '0315e58fa3c793a99d1e69029e2293939a8cefa090bdcaaf1d5da4c9b49fadee',
    'bin/shader-replace/3d121c93c7f9a057.compute.views': '39b1371c4493b018e14ecbbd2ff75e078da5656bcf1cf88e771899b534ea5d15',
    'bin/shader-replace/41d9434155880e8a.compute.dxil': 'ab5da42f0dde04373a78e3e8c2337f271f7c8830b0521aa6f935c5188d35b751',
    'bin/shader-replace/41d9434155880e8a.compute.views': 'c759c0fa0ba6fc056f8573176b3271844c9d38b0799d40627e921e394a871bda',
    'bin/shader-replace/43ce3255529b200a.compute.dxil': '93c58fd184abb76df06dd16013c4ae63062368e0752764d49c86122cbc97d572',
    'bin/shader-replace/43ce3255529b200a.compute.views': 'e16d4b6d9b6f933e4adc3e728f59c208b6e1a345410972dd846021292d2ca3c5',
    'bin/shader-replace/47c46db387f30d7e.compute.dxil': '6b86d2996dbce61afbb8548adbec30ebd74d37312b3d77e49910f420daa14af9',
    'bin/shader-replace/47c46db387f30d7e.compute.views': '8a89cb407d20fccec866b7b1df8ff997a4498619b8cf363cdcfa4e2e435b7c09',
    'bin/shader-replace/4e816e1ef600ddcf.compute.dxil': '544c5ee84185335aeb1acf64199221df6627e685ec1fe0e761dc4713c7b9621b',
    'bin/shader-replace/4e816e1ef600ddcf.compute.views': '6395f1a1c9fdeb8ee5bb9c76e8d90a10f74b9d63c0360a5978ed3a53b11d8c28',
    'bin/shader-replace/51ada146938b49a2.compute.dxil': '997c3ce7ebfc6fbb9890407931ad403710a1b916edb5a6e520c3e5db318d9f22',
    'bin/shader-replace/51ada146938b49a2.compute.views': '3d6eeba8a1ab25a37a93877f12d2abe8bf2e5465a24ad2bb7d787597a8197656',
    'bin/shader-replace/534b3645dd344ab2.compute.dxil': '2a7779f22d9b48914e3bb2bd674896b18958b2eb0d8c5fa1699f9b05d78c0478',
    'bin/shader-replace/534b3645dd344ab2.compute.views': 'd3d8acbaff7af277f5d0b1bae6ae85a88b1fa298cee556bc839ee96e7387ccc3',
    'bin/shader-replace/559d9f0184e15fe3.compute.dxil': 'e676a5e667f09bc45ec35f86e6d44d4f65d019fccd5ad7a7e968f2a9d962923c',
    'bin/shader-replace/559d9f0184e15fe3.compute.views': 'db10a48d6a086b51257543c7d3d2da86e28c138125ab7ceb1859ca92b31fb7b6',
    'bin/shader-replace/5f13c9550dc4ab39.compute.dxil': 'a2fbe555fffdc850c64832c1bdbbc5ab72f5c4d4dad46ca098c7a3b64f65c340',
    'bin/shader-replace/5f13c9550dc4ab39.compute.views': 'f1903fdc38e9a6facfbe02204bc8f6924651508acbf4b20beeb786a6a24b726e',
    'bin/shader-replace/645f920002a6a43f.compute.dxil': 'd7316f57cf7944aaedf91d1e0b3e3961ad68dab59d6b2836aa0e63d5e452a87f',
    'bin/shader-replace/645f920002a6a43f.compute.views': '1f85d50d059838331326db437973151d08f2c38c06f85f00938ef58c51c0970d',
    'bin/shader-replace/6871d6e4b3ac9a10.compute.dxil': '1012bc76bd5f5d22b989eacadaedcf18f45c0622baaa156c919491b2ad469681',
    'bin/shader-replace/693d1d787d4a22eb.compute.dxil': '5a88513fc849af04c5ad105ee62334e907619b75dce7e42c2d28971c1cdaf128',
    'bin/shader-replace/693d1d787d4a22eb.compute.views': '682e4e34d150c0028d266860a2f601e2c487b8598e93676371ccc8ec6546fd96',
    'bin/shader-replace/6d7fe7745ab9c6d8.compute.dxil': '0e83b458a2fde9093271a1497b35ae72b7d2c0a78722915385e6ede1731bdd3f',
    'bin/shader-replace/6d7fe7745ab9c6d8.compute.views': 'ac1d543e36c1e554482959087b2e367f8136394d2b7c2c1e0b35d5b323d24ad7',
    'bin/shader-replace/7c1419b5888b6d38.compute.dxil': '6cbb6ed6fc7bcc4b8f58b47e21449f4db300d20b8711b02def9c86ba3c96c17b',
    'bin/shader-replace/7c649c422f6208e4.pixel.dxil': '20363f616ce6d4a1b0dc8bba70c318a238c759f1fe398244c4656857af654e2e',
    'bin/shader-replace/7ec122fc9eedf367.compute.dxil': '5bd779218d96b170622fb05b3d508500ae862947d92632b490eeeaefb369bc02',
    'bin/shader-replace/7ec122fc9eedf367.compute.views': '57617723f910e011eba98652829bc17e23253fce4e69a800bcd22895841fc27b',
    'bin/shader-replace/813783478ebb80e6.compute.dxil': 'e93886eb8a3b0cdd112c570299a64aa39fd0bb68fd4c4c3e983a623e3d33c35a',
    'bin/shader-replace/813783478ebb80e6.compute.views': 'd81c1849900a9777cb9f8caebf042117d74818e1e19153d63e834d98acc1ca68',
    'bin/shader-replace/881646f629ed5b13.compute.dxil': '1028da1f8450186ba08c83dfb93c5856eeea82183b335849e2454055ed9d1f61',
    'bin/shader-replace/881646f629ed5b13.compute.views': '5427b56c951ebe9845073ddd634de502a206257fed4aefb63c590e8769adab5b',
    'bin/shader-replace/8e5d070d8d4793ea.compute.dxil': 'fa9c60e7ecb08ad8b4cd6b0d84787ac5e9d5cbc63ae7f1d057d257e152303323',
    'bin/shader-replace/8e5d070d8d4793ea.compute.views': 'e015b0b586be0d04af7dc5b7ca47a604dda085d17eebb0e0d463b54efbbc4a77',
    'bin/shader-replace/926c46bab3b86bd6.compute.dxil': 'a05370a5e738ead4809067e1a5ee582b848eb7844b0643ea97a2e39ffc9558e1',
    'bin/shader-replace/96ccb14ef981fd85.compute.dxil': '889d23fae626be1f06fddb6e9bcdb1d56bb180176ecd1432ca5830a6ff17b3e3',
    'bin/shader-replace/96ccb14ef981fd85.compute.interface': '9149dad9066035885aa97213f3d0e42ce5d48ee798a0b89686e8ae928f9842b6',
    'bin/shader-replace/96ccb14ef981fd85.compute.views': '02ce8ca6372d63d428ff9e2c26f447514c62137041c8e04a74a7b89f24681280',
    'bin/shader-replace/9701445db7a7e2f9.compute.dxil': 'd42b03738cefe75e2c50d7dafcf599d1b089f9a4f748859e5678aa02f80aacbb',
    'bin/shader-replace/9701445db7a7e2f9.compute.views': '9294c3485e21560c4508dea3087131c787e67404b244c06a5b22f47a2e2c266e',
    'bin/shader-replace/9ac4b1d124bf5473.compute.dxil': '0db2016e7e4f61fda167d0e2f4006da48b2fa612bcea0d57ce2b9d9d78bfe0e9',
    'bin/shader-replace/9ac4b1d124bf5473.compute.views': 'a1d61aee22cdf8252290c2ff1b55ef5fa7d313065f90048641194412848888f3',
    'bin/shader-replace/9ad3577822ed8af2.compute.dxil': '1680dae940caee9660c5ee72a267b1f37e23a404449d4bab57d377b9e5b3fdff',
    'bin/shader-replace/9ad3577822ed8af2.compute.views': 'a5b50ae1e3c75ac7b9b39d26b3af426399300f4b3cb539b5d2d0cfc5dda9de51',
    'bin/shader-replace/a10179ab7eda0dc3.compute.dxil': '01af97f7b47d2efea8d956bd942db77143ee7af356f8a38bb0775650fee675c1',
    'bin/shader-replace/a1b20bc47e3c9597.compute.dxil': '14c053aebd01b6216bf23787b821ebce67087ff332abfb5e5f0498ba66774380',
    'bin/shader-replace/a1b20bc47e3c9597.compute.views': 'da9e937f22ae0d36e37f3c0269be7a1b117fc06308eb9a8ca7c96c852d722842',
    'bin/shader-replace/a1bf269d5b19f025.compute.dxil': '137fb01372d10cba41ab9a55e625188f0c4c7a9b78bca747c21e0df4fb8fc420',
    'bin/shader-replace/a41f0b553a07e79d.compute.dxil': 'c70c36663c578dea82a0898f3f3a4c14f42a515418ff22641aebeb8b046923fb',
    'bin/shader-replace/a41f0b553a07e79d.compute.views': 'b89462b632de3dfdbd2ce1eaf51ec9c988575c5ef64745a1d6b38cfdbbcecb87',
    'bin/shader-replace/a74a0746279f960d.compute.dxil': '6f4a80ad74c2c6f858d44b5e374a0b8900609acb0a25f6658668ab35856be555',
    'bin/shader-replace/a74a0746279f960d.compute.views': 'bcb0bcdc4b73fb4cfd9268c1a4de907394b922de990cf7bafa27958d8b8115fb',
    'bin/shader-replace/a96bb7e19625fc8d.compute.dxil': 'ffa95a7189b0ef018568f58eb1b7d3936e5f64e09e1ee5859ba6d619eb03a9d3',
    'bin/shader-replace/a96bb7e19625fc8d.compute.views': 'd978574555e3679ccebc4ad9a757836aa928804ee483191085be7b8ec2065361',
    'bin/shader-replace/aeb93e0888250bd3.compute.dxil': 'f049aeccc58a5cc85d7c21c22842af85c6bc7aa64c07b7d0f3fa60c1f2f016f5',
    'bin/shader-replace/aeb93e0888250bd3.compute.views': 'bcb0bcdc4b73fb4cfd9268c1a4de907394b922de990cf7bafa27958d8b8115fb',
    'bin/shader-replace/afeea48bbb9913ad.compute.dxil': 'f649bf7f55f94bb93a02bd72993f5ea272d5af9bf5203b420c8ac7653dab813d',
    'bin/shader-replace/afeea48bbb9913ad.compute.views': 'b21b165b9ca974373b70c08573c38ce8457925dccc9e2b7d36a4f23a2dbba610',
    'bin/shader-replace/b0f711280e298008.compute.dxil': 'b117adce8956a4f32511bd2ca6e2b728953f28e9aa1f5d721107ddcdf7016c10',
    'bin/shader-replace/b0f711280e298008.compute.views': 'eafd915b372154891e8a8972b04dd6ad5ade03ee151a2ce4d497f86f660d15cb',
    'bin/shader-replace/b1e1f8b58b12a8bb.compute.dxil': '9f99db75806cf6f6f647add6bd4a393c912cd7b6fac345544654c1ffb9fd1205',
    'bin/shader-replace/b1e1f8b58b12a8bb.compute.views': '75620c505692974a7fe088f78f4034db307c7ccb823477555afd0804a35258d6',
    'bin/shader-replace/b1eb5db361c10621.compute.dxil': 'be8de745c2b611e4b80f716f4dc83e7898440cc19c1be0e880a6e98cae600ec2',
    'bin/shader-replace/b58eb3ca6ee46427.compute.dxil': '30b97ffc05ca152ba40f8c72570956c87d8552eeaef4640f75c956bfad89dd20',
    'bin/shader-replace/b58eb3ca6ee46427.compute.views': 'ef51106a7e4d434224cbc6ca94d441c1a76a22c0bbd2acdf470e68788b80bc46',
    'bin/shader-replace/b8f3f7979d6bbc50.compute.dxil': 'aed710e0c4e17df7a9bbe085fb559ab888ec040c8ecc51294db2674a628ab32b',
    'bin/shader-replace/b96880482a17f632.compute.dxil': '708a2fc4c4a71fedd3155eb5437b53bb9d6d247816428364dd3651195272765c',
    'bin/shader-replace/be1e7049f0bd75d0.compute.dxil': '149878d8184a35d7c3651648e1320cafc7711cf095408c5f155db1be5406760d',
    'bin/shader-replace/be1e7049f0bd75d0.compute.views': 'a7ba78180833b496085a59299d7b3cc6f94ac833f6e0676cba60761ab9b0f0a4',
    'bin/shader-replace/be59cd593738e557.compute.dxil': '7e13b167aaf806c35f88b9bcd3a0664dbde2cc7374b75322b7fea2bc14c491a5',
    'bin/shader-replace/be59cd593738e557.compute.views': 'a6f86a0caa0f06a5f343daaf510f43aaa47d851f916d8b4c769691174ccdc96a',
    'bin/shader-replace/c07823591d4c66c0.compute.dxil': 'e7e907247c026568b09a48ac447a6adad0a11effe239d95249294681500bfd53',
    'bin/shader-replace/c2d3fdeffa839418.compute.dxil': '1378591e43179a5dd2b1814cec4ec3fe06fa3d23290340050d8104f930e244b2',
    'bin/shader-replace/c2d3fdeffa839418.compute.views': '88de9a33971c12d67111e4393dc358d1195a679b488dc97f37f0bbd1c95dbfc3',
    'bin/shader-replace/c3f65a5eb6b8cbb3.pixel.dxil': 'dc24a4bba3c202483fc2753fc00ffdaafe65b8f95b5f1a76afe3aa12badc02a3',
    'bin/shader-replace/c4183d3cbee28e8e.compute.dxil': '4cce2ebea14cb29cb1e040050a4334b370a3882f560c7226b254f4ed4db017c6',
    'bin/shader-replace/c44697c4f620d86e.compute.dxil': '149878d8184a35d7c3651648e1320cafc7711cf095408c5f155db1be5406760d',
    'bin/shader-replace/c44697c4f620d86e.compute.views': 'a7ba78180833b496085a59299d7b3cc6f94ac833f6e0676cba60761ab9b0f0a4',
    'bin/shader-replace/ca91c1392fd098a4.compute.dxil': 'f15322adaaadee2ea93fce07ffa027ba3f2157bdfe5012f6766170c2243d8df3',
    'bin/shader-replace/ca91c1392fd098a4.compute.views': '46791609a63699e676c3c0321528cfdd95d622ed2a736a83b06aac08afa58bde',
    'bin/shader-replace/caf96a3229145fa6.compute.dxil': '367867ad4bf7095e94a2324e28bc027102b6d35dd1463847a0c9de96b98c46ae',
    'bin/shader-replace/caf96a3229145fa6.compute.views': '090d63a6dcd101bfc55981abd0f462f12aa185a3f38498c21fdeae2e723f83c3',
    'bin/shader-replace/d3c330847c597f3c.compute.dxil': 'a1633a7dbed2239fd76db764ced0d91cdd4e38602d0ac8b656199736790a8bb7',
    'bin/shader-replace/d50c03da6d935d87.compute.dxil': '18cf0f1d27a69f6b103684b87afa3f0fa72e72b6e00c65b99958f81093e8f338',
    'bin/shader-replace/d50c03da6d935d87.compute.views': '501409ad5b1e97399fdf86c1b163e9cfd5fd8c057c6bcae949a1ae6108e5b6ee',
    'bin/shader-replace/d5f6125b52723fc9.compute.dxil': 'f15322adaaadee2ea93fce07ffa027ba3f2157bdfe5012f6766170c2243d8df3',
    'bin/shader-replace/d5f6125b52723fc9.compute.views': 'fca72df707d143ab68051297672ab981236d9b47b4ecd957cb1e6ed585835d76',
    'bin/shader-replace/d72397c79be4bd1a.compute.dxil': '5346936f0a20ff85c1d9f16699f1ab5fc9df167ca80f3e48138b36ecc6a108e5',
    'bin/shader-replace/dbdbf36298727135.compute.dxil': 'ceb3d99a134071d70c99c5291a53f920b3c0758bff6fb2bd57652c26589f6e67',
    'bin/shader-replace/dbdbf36298727135.compute.interface': 'd2a68657eb4e9b034a15b8ee5a6249cd0091ae5d1397d9613e65cc39f8b919e8',
    'bin/shader-replace/dbdbf36298727135.compute.views': '8fc2be7d727c1305401f3636e2af3d63c8bbddba60f74ee2bd6022b780596d08',
    'bin/shader-replace/e4a9f58e3acfcf7b.compute.dxil': '70afa2a75e213ba786082a09c71608c66f24bcba4f03c197de09da2da77ca52f',
    'bin/shader-replace/e8c962358d862e3f.compute.dxil': '20024e67de396a97d762fb7ed93845b0f5ac8fef7512a70a98d81d2f740e63b8',
    'bin/shader-replace/e8c962358d862e3f.compute.views': '35c0ff6f8ec48a7eb8fa82281441a835a5da5e3095049ff4802b1bd0411a3c0f',
    'bin/shader-replace/e9c39e7efe3c508d.compute.dxil': '7e8b3ad8d12560f8a34ec49fb816ae1aac53532d254ad66ced67d1ddb1392e3a',
    'bin/shader-replace/e9c39e7efe3c508d.compute.views': 'c30c2ad58a1892e8745c9b3f8c02b47004a3c4ed7c2d766a2a948559c3a151b7',
    'bin/shader-replace/ecbdc68c0c21db6f.compute.dxil': '456e04c784a4e95faf74e9990677d0d4e81e529ce384122b8ebbbd8c45d469ab',
    'bin/shader-replace/f22a76fcb967ee59.compute.dxil': '7c110f60252022b5959c9521773b0c8a58018b205ab7677cb70c396de48b6522',
    'bin/shader-replace/f22a76fcb967ee59.compute.views': '1565712af5fdb73179514b98d63cd0c099867ed5b3f7ba0074bb244fef00bc7f',
    'bin/shader-replace/f607780aa8e502d0.compute.dxil': '5e67b17159ac2ebe6d6f9978dc5835a7f115b7768d4806be774b200cef97e65b',
    'bin/shader-replace/f607780aa8e502d0.compute.views': '9ced871622a18c9f3ea08c9330a322e39c6338052072515118bb25d2cbbc5022',
    'bin/shader-replace/f656e96a62bb116b.compute.dxil': '3784f358bbe15843f4bd469ac090e6f985332ddc99f951a71914ccdbddebbda2',
    'bin/shader-replace/f656e96a62bb116b.compute.views': '4b3bd30493f945082e3d939a41cbc48df9bb8498baca0d91b9f010b3fbe33645',
    'bin/shader-replace/f76abe011ea678b3.compute.dxil': '87fcc1609a80e5466c78b050fce509120496f50b0a9152604ba582b6d78eaf22',
    'bin/shader-replace/f76abe011ea678b3.compute.views': '26b560e741df596114dc81cf5b8374f3226443172b716a143579ac6824868618',
    'bin/shader-replace/fb515ca95d694c18.compute.dxil': '17b6a340619e8045021b96b9a0c975cae09066f174ddef802b958891be16b2a5',
    'bin/shader-replace/fb515ca95d694c18.compute.views': 'e25e31d21f0e1432138beb36c2fafd4605bbf469c2bfb2d85e0fae2eb1c5e25d',
    'bin/shader-replace/ffd9788ba9fec033.compute.dxil': 'f0f27c243176a5fa9212790fca74d2c1b7bac965c85830bf80c81e34ce9d9264',
    'bin/shader-replace/ffd9788ba9fec033.compute.views': 'c0ef0cc6c2cfc7f986b51f9eb8686889e66981e27eb6959a2fd0b0cc732f6488',
    'bin/shader-replace/heap-2097152/002e93a6cc2aa355.compute.dxil': '18c4c355812464bf01d5f4c2a3ea33c74d60ecc7b6fde66171607793f85cba95',
    'bin/shader-replace/heap-2097152/02737aba304c298a.compute.dxil': '3bc06f2e6fdfb2b75b06cb1c543e35ed680150a4d0078d93f45058e53d708078',
    'bin/shader-replace/heap-2097152/07c93bfb77fecebb.compute.dxil': 'c547447a74ea9f003e204cee6aeaf278b00ab900553b9bd21b69f1d64cb8fbe3',
    'bin/shader-replace/heap-2097152/07fb4c723c4241ed.compute.dxil': '00bfc1facc1670d3f8b9926ce78fe321489aa95ed2734702c898aebf29bb8054',
    'bin/shader-replace/heap-2097152/0873f80dd84a3c5c.compute.dxil': '5fa48c4030f993814561c0d6e2fc60b506ea02a6d6b2ca49f6e949c2888bb318',
    'bin/shader-replace/heap-2097152/08e50a381bf0a55d.compute.dxil': 'bb2dc2b3c2cd9831a8c0ebdcc712bdf01ea235374bf8047d7fc0d77898ae2e5b',
    'bin/shader-replace/heap-2097152/0e64f14fae060d04.compute.dxil': '5116cbb3038b778e12b7bcff77d4ba6641cc11cca97b5daef42657e2defa0817',
    'bin/shader-replace/heap-2097152/0f9382de73901605.compute.dxil': '210c04933f306925e6492a64ee0ff443a68a92ece820060014a679b805e73b13',
    'bin/shader-replace/heap-2097152/0fa0a1fcb90a8d21.compute.dxil': 'ac0c3423052d4460ddeb728fb005571fc98032a074b3e2c673eba5dee90ead37',
    'bin/shader-replace/heap-2097152/1250dc0656b3c091.compute.dxil': 'bd2780051406210ab06b2b8a3bfe391779d8d87e623decbaf776f78621571b14',
    'bin/shader-replace/heap-2097152/136986812880cead.compute.dxil': 'fd45663893eafc7998afe053278e6b3b94598ecf4c331ab91373f4e98175e1b9',
    'bin/shader-replace/heap-2097152/17829ac71aab4e8d.compute.dxil': '8f39d16233d94383e709bbe7015e646dfed47dbb7cb84b87ff83fba92d5c4cc7',
    'bin/shader-replace/heap-2097152/191ecaed66eea3b1.compute.dxil': '9997bc407600d7be37a3b96081d7d114bce846af0bdaf3907defaa9d082037a4',
    'bin/shader-replace/heap-2097152/1f1fbd86759b3da2.compute.dxil': '930aef6f63605bc31aa2e36d9a1337b1c045e9d5dcc756c10b2c7b8a1c83b806',
    'bin/shader-replace/heap-2097152/221925bf9ed4e06e.compute.dxil': 'fb723339f0a968b9a038ada8999a6a4918b8ea1374f44f5046a4d29e2d555d43',
    'bin/shader-replace/heap-2097152/22f3f0f74693bff9.compute.dxil': 'a91f415f6e3befbbc1ee7d4fb91959c0513be99d4fed4f2dfec38b7b964ba172',
    'bin/shader-replace/heap-2097152/2561af9577c47289.compute.dxil': 'dc532eb6296ce5616626b2c38499035ca010752b9f9988a94b08d0b2a262f81b',
    'bin/shader-replace/heap-2097152/306e8053bb5c7b83.compute.dxil': '2e464d894cacbeeb2bdfe387426afb23bb4e6498342607ccb08c2aeb70be7826',
    'bin/shader-replace/heap-2097152/32ed072b9f845048.compute.dxil': '64ddbb4d7c8882caf06eb668a6a07c2b5ea314da531766217417f9809276e84f',
    'bin/shader-replace/heap-2097152/3592426e3e9142d8.compute.dxil': '7ae6df40a70c0ac97ca2d333e3e09f8fcc07f7f3e5555b27cc9bff148b885f6c',
    'bin/shader-replace/heap-2097152/36f04a4ed0ad1d9b.compute.dxil': '55308184adcf0b33486040cb7512290cb3fcb2ad5d89c6bc74dc37a3eea8eb5a',
    'bin/shader-replace/heap-2097152/381ef16494cc782d.compute.dxil': '444dd37f2ee4c72ebaac454753f52b106e734c7f1c3bf31c2e64cca0ed6f5ec2',
    'bin/shader-replace/heap-2097152/3adb6fc86da11a5b.compute.dxil': '289c71044a95ebca001935ac3a84eacec7d6cd010849dd2442bd01097c5a2706',
    'bin/shader-replace/heap-2097152/3d121c93c7f9a057.compute.dxil': 'cffcd53357dc506e11ed63e4a8fc305ec96895c54427e904f457152c3b2eef64',
    'bin/shader-replace/heap-2097152/41d9434155880e8a.compute.dxil': '1c8739689be9da45373e323d19820860ad3855824f2ac09d544adf749eef80f3',
    'bin/shader-replace/heap-2097152/43ce3255529b200a.compute.dxil': 'adfa57d57d6c6f1d49978d8836a4f8ac3d5ea9fab6ee7b6d3694a313e49e762b',
    'bin/shader-replace/heap-2097152/47c46db387f30d7e.compute.dxil': '92ade05a4f7e315ef1195d063fdc6daf3709a20d42bbf4cfaf1cd34c290c9e47',
    'bin/shader-replace/heap-2097152/4e816e1ef600ddcf.compute.dxil': '6ebb1f085a836cc382b7d82a877577745229c9a8fb3b13fd8ca3a21a830c586f',
    'bin/shader-replace/heap-2097152/51ada146938b49a2.compute.dxil': 'd110543c927e367fa4046bf4191a5b923fd9a82ec6039e9dad24604f9579655e',
    'bin/shader-replace/heap-2097152/534b3645dd344ab2.compute.dxil': '4b8d23fe4664372a6267c99e9f9430812b0d24bfd490761cf22a43b8838ae3e6',
    'bin/shader-replace/heap-2097152/559d9f0184e15fe3.compute.dxil': 'ed5600b9f33639898b9e702bc9e55607306119029fc096978e2b19f09afa7e21',
    'bin/shader-replace/heap-2097152/5f13c9550dc4ab39.compute.dxil': 'f690ba65f6dc80a2836e2efba6e879cadd44f82c931b9ceca092553cdcb97bd9',
    'bin/shader-replace/heap-2097152/645f920002a6a43f.compute.dxil': '88c01331b985d2ab54c3ecbbcbf6572611a580c06addd450756a3b81cafc8189',
    'bin/shader-replace/heap-2097152/6871d6e4b3ac9a10.compute.dxil': '73080a964e6b3b29f8603ac1ce92585fcd25dbcc1a6659fb9fe0de26422aa50c',
    'bin/shader-replace/heap-2097152/693d1d787d4a22eb.compute.dxil': '226c8026ea2fdb7d2dde1149a3dac6b3dbed21fdd45bd6665aff07a61c496f39',
    'bin/shader-replace/heap-2097152/6d7fe7745ab9c6d8.compute.dxil': '29cfee35080145abdd703044a82d0cfef8bcef31eec010d55c20604e04561563',
    'bin/shader-replace/heap-2097152/7c1419b5888b6d38.compute.dxil': '3ed85dcf6a5aa63f746f583667ae263ac2bc39ffb59a0bb05698523b6c839ec9',
    'bin/shader-replace/heap-2097152/7c649c422f6208e4.pixel.dxil': 'ed80b0e0b4572b352d6f905841b585edea2f7741bbfb1bd5901dddd81cc63525',
    'bin/shader-replace/heap-2097152/7ec122fc9eedf367.compute.dxil': '63451cdf432fcd32d2d214539361db2eb5858a8d1ff40ffd89975a0787aad5bd',
    'bin/shader-replace/heap-2097152/813783478ebb80e6.compute.dxil': 'fd730f9edf09c317b9bf387a3209649a0b1b354f89076afc1f75012e3e1c6e63',
    'bin/shader-replace/heap-2097152/881646f629ed5b13.compute.dxil': 'f3d67379de174232281fc594754eacc6bab6fcb53621089be9fb310bc0680897',
    'bin/shader-replace/heap-2097152/8e5d070d8d4793ea.compute.dxil': 'c0f8b36e4546567c1fc020388d71b3b169c7e6c9c1c15fc6049cc4a7a546f1fa',
    'bin/shader-replace/heap-2097152/926c46bab3b86bd6.compute.dxil': 'd445b864aef1414b51ba10ba13def336b0d9d42a9ade9b8b7b9c3fc1657801a1',
    'bin/shader-replace/heap-2097152/96ccb14ef981fd85.compute.dxil': 'd3556f5477e6c4157ef9906911c4b4b237c6d32063c0a2e4c6e65fb6abccec56',
    'bin/shader-replace/heap-2097152/9701445db7a7e2f9.compute.dxil': '556dd78d4d707f9c71c773eb32a7bab150dc72ebc670b7092804c16aecb20303',
    'bin/shader-replace/heap-2097152/9ac4b1d124bf5473.compute.dxil': '7290edde73689194e4d5710f5b5fbd0b2715122c6ec690166eb0826de6fd36f1',
    'bin/shader-replace/heap-2097152/9ad3577822ed8af2.compute.dxil': 'a9449fedfeed0625064b0ff7f8c5bdd801982b59dba0be950d2407983be5232a',
    'bin/shader-replace/heap-2097152/a10179ab7eda0dc3.compute.dxil': '5cf507fc06463f1d608969d885ff04d957e813fffdf8e2856f047a58e7d52893',
    'bin/shader-replace/heap-2097152/a1b20bc47e3c9597.compute.dxil': '0d5fd824f5efd34fc71f02e1fddcbd18e56a6174d0ffb983559b765ccde650d3',
    'bin/shader-replace/heap-2097152/a1bf269d5b19f025.compute.dxil': '05fed14781a14977a191375f83d56b6dbffe71362960c5c03b6dd35382994942',
    'bin/shader-replace/heap-2097152/a41f0b553a07e79d.compute.dxil': '410dea43e9752486abb84e6e4c7ff9b944ec29104795c630b366b8769317ef5b',
    'bin/shader-replace/heap-2097152/a74a0746279f960d.compute.dxil': 'ecba41b4f8c1c9c140708dcace87d9f21e76fd4e8264e636e70cb95f69adb7e5',
    'bin/shader-replace/heap-2097152/a96bb7e19625fc8d.compute.dxil': 'c83acdc859aaa539e8a5dfa5313d7f8960f04b810b5fe74618481f34f63c72ef',
    'bin/shader-replace/heap-2097152/aeb93e0888250bd3.compute.dxil': 'bb42069f2377157e675cca23dac640d634845bf160a1bb97b06bc34e0003b941',
    'bin/shader-replace/heap-2097152/afeea48bbb9913ad.compute.dxil': 'af61a9fecc09e8b7faf346d1817f25beed127229767d53730371b23f3694126a',
    'bin/shader-replace/heap-2097152/b0f711280e298008.compute.dxil': 'f8f707291fef52ac51cbb845984c4211c5900e10fca63b2088fe782ffb11839a',
    'bin/shader-replace/heap-2097152/b1e1f8b58b12a8bb.compute.dxil': '6b9f7be740ae16fa4c46bda664f58ffe66a5a6bc7b4c0acfe8306a3dbaa81706',
    'bin/shader-replace/heap-2097152/b1eb5db361c10621.compute.dxil': 'a423dc7fd10d128e5941a162c533b969b66c293a364df3933bb913d3295da897',
    'bin/shader-replace/heap-2097152/b58eb3ca6ee46427.compute.dxil': '8ce16770974ad4d9e9c1d8e3dfbdca4e56e74ba4b26c0ebfca164157d724d7d2',
    'bin/shader-replace/heap-2097152/b8f3f7979d6bbc50.compute.dxil': '4c6f60031bebc8059fd1d3bb0b9e13238603101624763ba2c638916eb4ccd99e',
    'bin/shader-replace/heap-2097152/b96880482a17f632.compute.dxil': '74ec426e8aff5ed22b49e6e8428edab6246029d158915e1b1d611f7254ed0839',
    'bin/shader-replace/heap-2097152/be1e7049f0bd75d0.compute.dxil': '689b8f15c962c549619702b6ecad6f91d5b9a53d335e490fdd3478b96629044d',
    'bin/shader-replace/heap-2097152/be59cd593738e557.compute.dxil': '64ac2c966f6a76e48f85c280af464b5c774555e1f3e9be649e1399b87c61337e',
    'bin/shader-replace/heap-2097152/c07823591d4c66c0.compute.dxil': '51065824ab440eac5e37b2924961ba1ccfcb4846151fdfd828aea6ca190c7a6c',
    'bin/shader-replace/heap-2097152/c2d3fdeffa839418.compute.dxil': 'ed527c335e97e9b6408e9a54080746345f701721aba790b9e393e801dd50c223',
    'bin/shader-replace/heap-2097152/c3f65a5eb6b8cbb3.pixel.dxil': 'a4a574df4c4b6d3169ab3dc544dc5e35f7fc5c5b69bdf242d048fed4360b213d',
    'bin/shader-replace/heap-2097152/c4183d3cbee28e8e.compute.dxil': 'bdcf86635a9a4b4a64331147808d39024218da42bdef3d760bf4423a465cfe58',
    'bin/shader-replace/heap-2097152/c44697c4f620d86e.compute.dxil': '689b8f15c962c549619702b6ecad6f91d5b9a53d335e490fdd3478b96629044d',
    'bin/shader-replace/heap-2097152/ca91c1392fd098a4.compute.dxil': '26d464823505941bebd842effb4fc20653f6bf48b71fef0faf5dc036560db56a',
    'bin/shader-replace/heap-2097152/caf96a3229145fa6.compute.dxil': '61137efefe5779924c4195fb49b0a13fc2de6caa5bdda109ae19226ef414a372',
    'bin/shader-replace/heap-2097152/d3c330847c597f3c.compute.dxil': '2917c06fa6b25aa39e930491dce0a6aea480cc84de3749a9bd3cf7a8bc1b106f',
    'bin/shader-replace/heap-2097152/d50c03da6d935d87.compute.dxil': 'b8bf954fbc7c18db6c914ba25608b9c18f55bc3b51724d73c265052d8908b543',
    'bin/shader-replace/heap-2097152/d5f6125b52723fc9.compute.dxil': '26d464823505941bebd842effb4fc20653f6bf48b71fef0faf5dc036560db56a',
    'bin/shader-replace/heap-2097152/d72397c79be4bd1a.compute.dxil': '5c082f58baf49939ec3afeaf4806b4e82d0829676d3dbd97b981a9c99edd1395',
    'bin/shader-replace/heap-2097152/dbdbf36298727135.compute.dxil': 'b07d84745d95b8559a842fd9bfb12218de5e79771c30d596da3b4d364edaed09',
    'bin/shader-replace/heap-2097152/e4a9f58e3acfcf7b.compute.dxil': 'ff977fac9ee13ce024760bd58b0afc98b9c4299ab7d85968bac00888653ee7c3',
    'bin/shader-replace/heap-2097152/e8c962358d862e3f.compute.dxil': 'f489ba324c004739dae3fb6c18d9c5f6916700f185aa853565f16889c9f1e547',
    'bin/shader-replace/heap-2097152/e9c39e7efe3c508d.compute.dxil': '9de13cda6a6365c59a410f103978451f8204d9203bd086f895ce6782fc179b31',
    'bin/shader-replace/heap-2097152/ecbdc68c0c21db6f.compute.dxil': 'fffd9b5447abbc425f862f80d8b184d6c51bf962f40141725d2bcb6232e114ec',
    'bin/shader-replace/heap-2097152/f22a76fcb967ee59.compute.dxil': '1dd6bde2150894dea9c501dce32ea22a39938b81d59720db4371c2bdf84d753a',
    'bin/shader-replace/heap-2097152/f607780aa8e502d0.compute.dxil': '71cce54e9eba48f12003be60589257ff24b0c24449eb59c092c3dd18353fd324',
    'bin/shader-replace/heap-2097152/f656e96a62bb116b.compute.dxil': '4e9895ecada0929faef6756e1c9da4ac3f901d9c04a714167c76f42120e8fa16',
    'bin/shader-replace/heap-2097152/f76abe011ea678b3.compute.dxil': '210c04933f306925e6492a64ee0ff443a68a92ece820060014a679b805e73b13',
    'bin/shader-replace/heap-2097152/fb515ca95d694c18.compute.dxil': '82115febd3644fa49caa0f99ad964e846a183b0b88fe6225b84461cebbb48d86',
    'bin/shader-replace/heap-2097152/ffd9788ba9fec033.compute.dxil': '92ba4502e9acacaf46b4f8ba015b646413a996c1d2eb12df121e8f8f9d7e069e',
}

def copy_windows(source, target):
    # Preserve Windows alternate streams, including any download warning.
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    copy = kernel.CopyFileW
    copy.argtypes = [ctypes.c_wchar_p, ctypes.c_wchar_p, ctypes.c_int]
    copy.restype = ctypes.c_int
    if not copy(str(source), str(target), 1):
        raise ctypes.WinError(ctypes.get_last_error())
    if not os.access(target, os.W_OK):
        target.chmod(0o666)


def require_compatible(sha):
    if sha in (D170, D171, D172):
        release = KNOWN_BUILDS[sha][0]
        for relative, expected in D170_COMPANIONS.items():
            p=ROOT
            for part in relative.split("/"):
                p=p/part
                if not p.exists():
                    raise ValueError(f"已识别 {release}，但当前底包缺少配套文件：{relative}。请使用对应整包。")
                plain(p)
            if not p.is_file() or digest(p) != expected:
                raise ValueError(f"已识别 {release}，但配套文件不同：{relative}。请使用对应整包。")
        return
    if sha in COMPATIBLE_EXES:
        return
    known = KNOWN_BUILDS.get(sha)
    if known and not known[0].startswith("DelusionFix "):
        raise ValueError("这是 LARP 原版或 L 组构建，不会覆盖 DelusionFix。请用对应整包，再导入迁移包。")
    raise ValueError("未核实这个 EXE 与当前 DelusionFix 底包的着色器和运行库兼容，未替换。请使用对应整包，再导入迁移包。")

def prepare_build_info(stage, sha):
    """Describe the installed EXE only, without executing it or trusting its name."""
    report = ROOT / "构建信息.txt"
    if report.exists() or report.is_symlink():
        plain(report)
    known = KNOWN_BUILDS.get(sha)
    title = ((known[0] if known[0].startswith("DelusionFix ") else "LARP " + known[0]) + f" ({known[1]})") if known else "LARP 当前 EXE：版本未识别"
    if known and report.is_file():
        old_text = report.read_text(encoding="utf-8-sig", errors="replace")
        current_sha = f"当前 EXE SHA-256：{sha}".casefold()
        version_on_first_line = re.match(
            r"^LARP " + re.escape(known[0]) + r"(?=\s|$)", old_text
        )
        if current_sha in old_text.casefold() or (
            version_on_first_line and f"本地构建 SHA-256：{sha}".casefold() in old_text.casefold()
        ):
            return report, None, title
    lines = [title, f"当前 EXE SHA-256：{sha.upper()}"]
    if known:
        lines.append(f"上游基线：{known[2]}")
    else:
        lines.append("此哈希不在工具箱的已核实版本表中，不能用文件名推断版本。")
    lines.append("以上只描述 bin/larp.exe。对应源码、着色器及其他底包文件未随 EXE 替换。")
    temp = stage / "build-info.txt"
    temp.write_text("\n".join(lines) + "\n", encoding="utf-8-sig")
    return report, temp, title

def publish_build_info(report, temp, title):
    if temp is not None:
        os.replace(temp, report)
        print(f"构建信息已同步：{title}")



def main():
    print("先退出游戏和预热。拖入已经解压的 D 组 bin/larp.exe；支持配套文件匹配的官方 1.7.0 / 1.7.1 / 1.7.2。")
    raw = input("EXE 路径（直接回车取消）：").strip().strip('"')
    if not raw:
        return
    given = Path(raw)
    candidate = given.resolve()
    verify_larp(candidate, given.name)
    candidate_digest = digest(candidate)
    # SHA identifies the version regardless of candidate file name.
    if candidate_digest not in COMPATIBLE_EXES and candidate_digest not in (D170, D171, D172):
        require_compatible(candidate_digest)
    bindir = ROOT/"bin"
    active = bindir/"larp.exe"
    plain(bindir)
    plain(active)
    idle(active)
    try:
        lock = (bindir/".larp-exe-update.lock").open("xb")
    except FileExistsError:
        raise ValueError("另一个更新窗口正在使用便携包；关闭后再试。") from None
    try:
        old_digest = digest(active)
        if candidate_digest == old_digest:
            require_compatible(old_digest)
            with tempfile.TemporaryDirectory(prefix=".larp-info-", dir=ROOT) as tmp:
                publish_build_info(*prepare_build_info(Path(tmp), old_digest))
            print("EXE 已相同，无需替换。")
            return
        with tempfile.TemporaryDirectory(prefix=".larp-exe-",dir=bindir) as tmp:
            stage = Path(tmp)
            new, old = stage/"incoming.exe", stage/"previous.exe"
            copy_windows(candidate, new)
            verify_larp(new, given.name)
            new_digest = digest(new)
            if new_digest != candidate_digest:
                raise ValueError("复制时来源文件有变化，未替换。")
            require_compatible(new_digest)
            copy_windows(active, old)
            if digest(old)!=old_digest or digest(active)!=old_digest:
                raise ValueError("现有 EXE 刚被改动，请再试。")
            idle(active)
            backup_dir=ROOT/"update-backup"
            backup_dir.mkdir(exist_ok=True)
            plain(backup_dir)
            os.replace(old,backup_dir/"larp.previous.exe")
            report, info, title = prepare_build_info(stage, new_digest)
            replace_active(new, active)
            try:
                publish_build_info(report, info, title)
            except OSError as exc:
                raise ValueError("EXE 已替换，但构建信息无法写入；检查文件权限，再拖入同一 EXE 补写。") from exc
        print("替换完成。存档、设置与缓存未改动。")
        if new_digest == D172:
            print("已切换 D 组 1.7.2 EXE；1.7.1 着色器缓存可沿用。")
        if new_digest == D171:
            print("已切换 D 组 1.7.1 EXE；着色器翻译有变更，首次运行会重新编译。上一份 EXE 位于 update-backup/larp.previous.exe。")
        if new_digest == D170:
            print("已切换 D 组 1.7.0 EXE；首次启动可能重建部分着色器。上一份 EXE 位于 update-backup/larp.previous.exe。")
    finally:
        lock.close()
        (bindir/".larp-exe-update.lock").unlink(missing_ok=True)

if __name__ == "__main__":
    try:
        main()
    except (Exception, KeyboardInterrupt) as exc:
        print(f"未完成：{exc}")
        raise SystemExit(1)
