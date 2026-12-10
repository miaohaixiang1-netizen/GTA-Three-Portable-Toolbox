"""LARP portable updater with release provenance and companion-file checks."""
import csv
import ctypes
import hashlib
import mmap
import os
from pathlib import Path
import re
import shutil
import struct
import sys
import subprocess
import tempfile
import json
import urllib.request
from urllib.parse import urlsplit
import zipfile

ROOT = Path(__file__).resolve().parent
LIMIT = 256 * 1024**2

def digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()

def verify_larp(path, original_name):
    if Path(original_name).suffix.casefold() != ".exe" or not path.is_file() or not 256 <= path.stat().st_size <= LIMIT:
        raise ValueError("请选择已解压的 LARP EXE（不要拖 ZIP 或文件夹）。")
    with path.open("rb") as f, mmap.mmap(f.fileno(), 0, access=mmap.ACCESS_READ) as data:
        offset, = struct.unpack_from("<I", data, 0x3c)
        if data[:2] != b"MZ" or offset < 64 or offset+26 > len(data) or data[offset:offset+4] != b"PE\0\0":
            raise ValueError("这不是有效的 Windows EXE。")
        machine, = struct.unpack_from("<H", data, offset+4)
        flags, optional = struct.unpack_from("<HH", data, offset+22)
        if machine != 0x8664 or not flags & 2 or flags & 0x2000 or optional != 0x20b:
            raise ValueError("请选择 LARP 的 Windows x64 EXE，不是 DLL 或其他平台版本。")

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
    "cb992ae9a72b8b2f34d681796bf3fdd59bf88f9ea70cad04a57653709dac1081": ("v1.3.1-rc.3", "Windows NVIDIA 上游预发布版", "e142346ef83965c3fccb651859a118b2a3f15e08"),
    "62d78fe11dd3ae0d8da685df95b7f5a0fdc28ba5f061db7185bb47f948fa77ac":
        ("v1.2.6-rc.1", "Windows NVIDIA 上游预发布版", "6e1c82a249eb1ccbfc7827e426aa54cdb86d12d6"),
    "81c91bd9cb52651537b29d1d1e05b83b15b553514357d7ad21eeed4db2c8f897":
        ("v1.2.4", "Windows NVIDIA 上游发布版", "00af3db"),
    '31f7ebeee24de2737569aef98f3379d3a88c24c5d7ab1377b8d574a9007fd81a': ('v1.2.3', 'Windows NVIDIA 便携自编译', 'eb85fe362f24b4c7379e20e68ad657e33910d0b6'),
    '7f8b3a5d0e84d1d990cdd184ba95ffa207a73ffe53c0cfc7f81663567c301607': ('v1.2.3', 'Windows NVIDIA 上游发布版', 'eb85fe362f24b4c7379e20e68ad657e33910d0b6'),
    "059d87aea6f4af288017eb22ea536ea2d0f246652bfe246a9341183677895296":
        ("DelusionFix v1.6.0 8GB", "Windows NVIDIA 上游发布版", "1aa6a9f8e65bcebf7a19d6f239d749af8185c49a"),
    "b3cba7b123711ccf2f83a645672c425557b4bf23581136265ffda15e9290cc62":
        ("v1.2.1", "Windows NVIDIA 便携自编译", "2d63cd79"),
    "2d5aab6be6af16e9c6c86c825620a9f0a4419eed908ec9e3626fed11199ef492":
        ("v1.2.2", "Windows NVIDIA 便携自编译", "3a4c0c7829b8d07d7fb9cdcdf45763f685686468"),
    "992b746e02ed29ac90e1a77a85eea6949b4ff198c163a694ed7e329a00ac6278":
        ("v1.2.2", "Windows NVIDIA 上游发布版", "3a4c0c7829b8d07d7fb9cdcdf45763f685686468"),
}

# Verified against the bundled Windows NVIDIA resources; works without a network connection.
VERIFIED_OFFLINE = {
    "31f7ebeee24de2737569aef98f3379d3a88c24c5d7ab1377b8d574a9007fd81a",
    "7f8b3a5d0e84d1d990cdd184ba95ffa207a73ffe53c0cfc7f81663567c301607",
}
CURRENT_RELEASE_HASH = "81c91bd9cb52651537b29d1d1e05b83b15b553514357d7ad21eeed4db2c8f897"
CURRENT_RELEASE_ARCHIVE = "5476a555838c7bf5b4c64cec488a2ce587dc8289485619cf8f6cfadcce96bf65"
# This manifest describes the exact companion binaries shipped in the official
# Windows NVIDIA update. Populate it from the verified archive at build time.
OFFLINE_COMPANIONS = [('bin/shader-replace/002e93a6cc2aa355.compute.dxil', '3607d118f1ec7dbca01d3253e265871f09650cb93a8d7aa58032a3d94e1d6e13'), ('bin/shader-replace/002e93a6cc2aa355.compute.interface', '1d48092f7ddacfac7162f30d7f12e4801a52840c5072d732af0931e748c80908'), ('bin/shader-replace/002e93a6cc2aa355.compute.views', '7126f85a9f064e7dccc50e3bb2ebbce23331ecee544da7cb6b2c5ff1f0e739bb'), ('bin/shader-replace/02737aba304c298a.compute.dxil', '55df5177b7287b24f78c6d52779c64f86e9a5af8afc131bcc6bef3568c3a71d0'), ('bin/shader-replace/02737aba304c298a.compute.views', '877c95c95cdf63b96a6f7a9369f70e439598fe886a46930c163bd4e344c05c1c'), ('bin/shader-replace/07c93bfb77fecebb.compute.dxil', '0b6c5ca7eba9a46e7e7125f22d50e9d0c33c5f1f8e3508e1172bdb624444c536'), ('bin/shader-replace/07c93bfb77fecebb.compute.interface', 'f075e8bae00fd0f80d636bb15bf5c68c0ea430870de2efdfc5ce2fcf6fff67c3'), ('bin/shader-replace/07c93bfb77fecebb.compute.views', '73129455323847d38a3d3d6e7b79b5e841417beaf42933924bacb4298f336391'), ('bin/shader-replace/07fb4c723c4241ed.compute.dxil', '8ae63951d61f2ad73d8bbc4846c423971399adc78be270a053d4c192c9bd32f7'), ('bin/shader-replace/0873f80dd84a3c5c.compute.dxil', 'ff9217f80f3a8e83963dfe97405b28dd0fca5fb259f1c2b2a9747a40251ef995'), ('bin/shader-replace/0873f80dd84a3c5c.compute.views', '3d6eeba8a1ab25a37a93877f12d2abe8bf2e5465a24ad2bb7d787597a8197656'), ('bin/shader-replace/08e50a381bf0a55d.compute.dxil', 'c8ddd30714d2affa6bc2e647865cbb2afa3d39b2d3fd28bc3f4fb5ad020a9c50'), ('bin/shader-replace/08e50a381bf0a55d.compute.views', 'bffc79f1ff487e6dc688aed8c5eec8148b18389bd6a3385b14e075730956fb8a'), ('bin/shader-replace/0e64f14fae060d04.compute.dxil', '471ab9cf66f1e6853e7a06eaaa23ac45d9875efd18bffe59753172adf7af9359'), ('bin/shader-replace/0e64f14fae060d04.compute.interface', '6c1730e02e084751a8e948605ee01fc74906234b8651b189ded108857b2e9f09'), ('bin/shader-replace/0e64f14fae060d04.compute.views', '5312edea3305fcc21165bee3dec7f9f8ace21897573f022766e16e78ec945c15'), ('bin/shader-replace/0f9382de73901605.compute.dxil', '245f06cd3e9cd173c0118633514b51d198e73c18743254b828a7e2fd71ef078d'), ('bin/shader-replace/0f9382de73901605.compute.views', 'fc87b032423b103b21b45605e9016f95818075f9f88d8a8988c86debd7abd273'), ('bin/shader-replace/0fa0a1fcb90a8d21.compute.dxil', '33ee54744592e2e25406713011336b19707826abb1d9b9368790a784aef71b74'), ('bin/shader-replace/0fa0a1fcb90a8d21.compute.views', 'b53ca1d46d93935af99bc2546eb26e808c3d7d531e00f7fda4f7da682762cdfb'), ('bin/shader-replace/1250dc0656b3c091.compute.dxil', '09c6bece9fc8964562ddc60e0bc5dd5f40668d69a0c964bcae8611fd97a9e692'), ('bin/shader-replace/1250dc0656b3c091.compute.views', '2f3cfc3457fca89e447a4d5699b0f5c7e7948cc7f3088dea93697047c05056fd'), ('bin/shader-replace/136986812880cead.compute.dxil', 'c65809a18dc9f207d1a736ee97da43c02323ee42a5159625dcbf0954b3a33a8a'), ('bin/shader-replace/17829ac71aab4e8d.compute.dxil', 'd6c7e7e9eb4b42d3c0fc54535b06c6858da0fbf09bf092bd3d59793c3c89b854'), ('bin/shader-replace/17829ac71aab4e8d.compute.views', '7bb487730bb950575d38746ffb8f4e572831a30d0ed40f514c53f6cac51c47b3'), ('bin/shader-replace/191ecaed66eea3b1.compute.dxil', '90d431074ef50c8092ba02fce3b744311720097c9e6c5151388a17e8147c7618'), ('bin/shader-replace/1aa247ed3653b616.compute.dxil', '390ffec10220d516bfd2aa332ad335ef0f5f6582a26103cc7ea283abb41088c7'), ('bin/shader-replace/1f1fbd86759b3da2.compute.dxil', '07cd9893a35443cd248bd736e6185b9f806dd7bc7b1cdf91b6255e3fb276dcdd'), ('bin/shader-replace/221925bf9ed4e06e.compute.dxil', 'b206e232646a3bae2d6d68ae56d5896455e24d210504d87f9ce78779164ae191'), ('bin/shader-replace/221925bf9ed4e06e.compute.views', '2a0ecaa86cd4df8c4137b1324b4a79e250f4e1b2e5676fff6e16de41ccbbac05'), ('bin/shader-replace/22f3f0f74693bff9.compute.dxil', 'cbf87b8056650ec568b2bf112c1c50678d9d8bdfc16823ee108492ce5d276493'), ('bin/shader-replace/22f3f0f74693bff9.compute.views', 'e45bc155913b06ad959604772748922894ed611a430f1bec46feeef4ca81eccf'), ('bin/shader-replace/2561af9577c47289.compute.dxil', 'e23b8ceb1be7337e717ebf50f3f2eb07f9244efb3b44743f1d5f82c56124b25d'), ('bin/shader-replace/306e8053bb5c7b83.compute.dxil', '3d32291bd41dc1ea0b21fe9a942aa160ef3c37c2b64000549aa2c577e8ae66cc'), ('bin/shader-replace/306e8053bb5c7b83.compute.views', 'f3ad218639a6aad1a8110a4f27006ce13f083bad981818e0b0377a8d49ab2b23'), ('bin/shader-replace/32ed072b9f845048.compute.dxil', 'c719c2b7c52e80d8f340e22bf307481313489c650272b9648174213fbc392623'), ('bin/shader-replace/32ed072b9f845048.compute.views', 'd913c2d182243a86697638bccffd4e40758be4360444768a9152bdd06361fd06'), ('bin/shader-replace/3592426e3e9142d8.compute.dxil', '455309228016c35c9101bc9e682d1d818a4fdbe5e0fc9a34295f7a72a9cdda8d'), ('bin/shader-replace/3592426e3e9142d8.compute.views', 'ef51106a7e4d434224cbc6ca94d441c1a76a22c0bbd2acdf470e68788b80bc46'), ('bin/shader-replace/36f04a4ed0ad1d9b.compute.dxil', '06fe2e072bf3cfffea1b5dc6fbe58f18d4649363571ec1df9f1dd73756f29f75'), ('bin/shader-replace/36f04a4ed0ad1d9b.compute.views', '7d23429092f44a34548ea7896c60b10db63a38acf41884b1f19c1b79c105e2cf'), ('bin/shader-replace/381ef16494cc782d.compute.dxil', '2aa3610ef5f01508c7b57f602e6721bc9207baeb650f4ba7062437cf77d9c4ef'), ('bin/shader-replace/381ef16494cc782d.compute.views', 'e0587003be55432308f06ff4043d1c93174446c5938a08c7932a9a1da9b3e260'), ('bin/shader-replace/3adb6fc86da11a5b.compute.dxil', '58730bd9133b1bbb3c2ccbdba1cf6b7f7e676451b61d008808249aad572b4a00'), ('bin/shader-replace/3adb6fc86da11a5b.compute.views', '38ea977e8549d83e71b7aabacd7689a621fb180e33ca112d311fd536112090b3'), ('bin/shader-replace/3d121c93c7f9a057.compute.dxil', '6486417d159ee8fe2df29dcfd928c9462a9abc3e5652ced67346e68e653cfb17'), ('bin/shader-replace/3d121c93c7f9a057.compute.views', '39b1371c4493b018e14ecbbd2ff75e078da5656bcf1cf88e771899b534ea5d15'), ('bin/shader-replace/41d9434155880e8a.compute.dxil', '0ef94978125df69f21a802aaee11abc3ee2751d071c8d38f92baf7c8a70d32a7'), ('bin/shader-replace/41d9434155880e8a.compute.views', 'c759c0fa0ba6fc056f8573176b3271844c9d38b0799d40627e921e394a871bda'), ('bin/shader-replace/43ce3255529b200a.compute.dxil', 'e204bbceb1154e506ed39e334cf31b02415cdde3e6d8fffc1d5c59e132cdb13f'), ('bin/shader-replace/43ce3255529b200a.compute.views', 'e16d4b6d9b6f933e4adc3e728f59c208b6e1a345410972dd846021292d2ca3c5'), ('bin/shader-replace/47c46db387f30d7e.compute.dxil', 'e28e6b6169e2e85414b4eb10ef91dde3a0710e4cdae9e6f9da2164a749942de2'), ('bin/shader-replace/47c46db387f30d7e.compute.views', '8a89cb407d20fccec866b7b1df8ff997a4498619b8cf363cdcfa4e2e435b7c09'), ('bin/shader-replace/4e816e1ef600ddcf.compute.dxil', 'cc97e463576fbe09a1e47a5b781d1917d6cc6fb597c89231e9acc285b7072ce6'), ('bin/shader-replace/4e816e1ef600ddcf.compute.views', '6395f1a1c9fdeb8ee5bb9c76e8d90a10f74b9d63c0360a5978ed3a53b11d8c28'), ('bin/shader-replace/51ada146938b49a2.compute.dxil', '8def4dcc1421470cc064c67917b4beb84ee9fe94b2e8e41e70d68e8fc37dc278'), ('bin/shader-replace/51ada146938b49a2.compute.views', '3d6eeba8a1ab25a37a93877f12d2abe8bf2e5465a24ad2bb7d787597a8197656'), ('bin/shader-replace/534b3645dd344ab2.compute.dxil', '7543b79118175c5de3eb714a8b8961dd5ec4ba74bab5b15b1615807c6dffcdfe'), ('bin/shader-replace/534b3645dd344ab2.compute.views', 'd3d8acbaff7af277f5d0b1bae6ae85a88b1fa298cee556bc839ee96e7387ccc3'), ('bin/shader-replace/559d9f0184e15fe3.compute.dxil', 'd3d3f7f2f7fcc10c2b9e54a130c24ffbb4f07153f9531cf86aea8dc880cc80f4'), ('bin/shader-replace/559d9f0184e15fe3.compute.views', 'db10a48d6a086b51257543c7d3d2da86e28c138125ab7ceb1859ca92b31fb7b6'), ('bin/shader-replace/5f13c9550dc4ab39.compute.dxil', '4541f55c5ff6d55f53e980c4e4c333eb46e1ca7a9270592526fb55e2fe70ed28'), ('bin/shader-replace/5f13c9550dc4ab39.compute.views', 'f1903fdc38e9a6facfbe02204bc8f6924651508acbf4b20beeb786a6a24b726e'), ('bin/shader-replace/645f920002a6a43f.compute.dxil', 'b8330d96ebd02f4db48f23c7fb91d496b8bed834c3e0f747fada7ea87e85f847'), ('bin/shader-replace/645f920002a6a43f.compute.views', '1f85d50d059838331326db437973151d08f2c38c06f85f00938ef58c51c0970d'), ('bin/shader-replace/6871d6e4b3ac9a10.compute.dxil', '28fbe937ffe9a1255f38879bdb0d5c1b95c0e57c2b9ada7afdb9860f5f2b300b'), ('bin/shader-replace/693d1d787d4a22eb.compute.dxil', '0bce52606e8c94c54cb588022e1d28e02e51b0a2d5565e7cbe824bf252260397'), ('bin/shader-replace/693d1d787d4a22eb.compute.views', '682e4e34d150c0028d266860a2f601e2c487b8598e93676371ccc8ec6546fd96'), ('bin/shader-replace/6d7fe7745ab9c6d8.compute.dxil', '3e7d5b6aca04d6c3cc9e782e933e095b3f27856a54a1ace979e09cffc5ee2a48'), ('bin/shader-replace/6d7fe7745ab9c6d8.compute.views', 'ac1d543e36c1e554482959087b2e367f8136394d2b7c2c1e0b35d5b323d24ad7'), ('bin/shader-replace/7c1419b5888b6d38.compute.dxil', 'c0d5cf7eb3808ba6cda2b64f5481c95a707ed3c3fdfe6252c50737e9d066a7eb'), ('bin/shader-replace/7c649c422f6208e4.pixel.dxil', '179908c57c02092b15cdf4ba18e6cece23ad80445f627b38c6e5744e3be0a866'), ('bin/shader-replace/7ec122fc9eedf367.compute.dxil', 'a3a8c78593d793cb73be91f7343716ef8d37c4acc3c76dffef607fc6dcd99ed5'), ('bin/shader-replace/7ec122fc9eedf367.compute.views', '57617723f910e011eba98652829bc17e23253fce4e69a800bcd22895841fc27b'), ('bin/shader-replace/813783478ebb80e6.compute.dxil', '0b4682945ccb665ccf62921681039ccf38a59bf30a4cb5f80a43549ef4547c14'), ('bin/shader-replace/813783478ebb80e6.compute.views', 'd81c1849900a9777cb9f8caebf042117d74818e1e19153d63e834d98acc1ca68'), ('bin/shader-replace/881646f629ed5b13.compute.dxil', 'b126670f616848b4a90512976f66471f076929f81adce4a709ba97014f5bea03'), ('bin/shader-replace/881646f629ed5b13.compute.views', '5427b56c951ebe9845073ddd634de502a206257fed4aefb63c590e8769adab5b'), ('bin/shader-replace/8e5d070d8d4793ea.compute.dxil', 'c7b3512575495ff6f292166734aa94ec32fee6633c6e2aaef6ece7667e1a06cb'), ('bin/shader-replace/8e5d070d8d4793ea.compute.views', 'e015b0b586be0d04af7dc5b7ca47a604dda085d17eebb0e0d463b54efbbc4a77'), ('bin/shader-replace/926c46bab3b86bd6.compute.dxil', 'eeaafcc5fe45bf3b918fcaab3e3d0345702c178fa9ec69b949f2c732b98ce55b'), ('bin/shader-replace/96ccb14ef981fd85.compute.dxil', '45b14a0f9bb1749fedb2226b18afbefabe55d3766c98d993f94bd09e6e8f45b1'), ('bin/shader-replace/96ccb14ef981fd85.compute.interface', '9149dad9066035885aa97213f3d0e42ce5d48ee798a0b89686e8ae928f9842b6'), ('bin/shader-replace/96ccb14ef981fd85.compute.views', '02ce8ca6372d63d428ff9e2c26f447514c62137041c8e04a74a7b89f24681280'), ('bin/shader-replace/9701445db7a7e2f9.compute.dxil', '8813719017ee85bc72678144520b94a73d4d9d899e241702a96c0f8b18498fbf'), ('bin/shader-replace/9701445db7a7e2f9.compute.views', '9294c3485e21560c4508dea3087131c787e67404b244c06a5b22f47a2e2c266e'), ('bin/shader-replace/9ac4b1d124bf5473.compute.dxil', 'b243b6103925c226aa09e83946b0a7d5ea230dc51b28acf11709f0d3f918d62b'), ('bin/shader-replace/9ac4b1d124bf5473.compute.views', 'a1d61aee22cdf8252290c2ff1b55ef5fa7d313065f90048641194412848888f3'), ('bin/shader-replace/9ad3577822ed8af2.compute.dxil', '1585260e9e793e02d6b29d75c17c0546d81a45f5f5fdb82ec9e98cdcfef33782'), ('bin/shader-replace/9ad3577822ed8af2.compute.views', 'a5b50ae1e3c75ac7b9b39d26b3af426399300f4b3cb539b5d2d0cfc5dda9de51'), ('bin/shader-replace/a10179ab7eda0dc3.compute.dxil', 'fc6f16139518ab1e2805c687b62091341d1b3d895373797efd0640697872fd09'), ('bin/shader-replace/a1b20bc47e3c9597.compute.dxil', '91467bd956487dd291da568f408016cf8ce2eb9898902e174c1176e388ef6e8e'), ('bin/shader-replace/a1b20bc47e3c9597.compute.views', 'da9e937f22ae0d36e37f3c0269be7a1b117fc06308eb9a8ca7c96c852d722842'), ('bin/shader-replace/a1bf269d5b19f025.compute.dxil', '27a395fe3ddcc7129e8ae51d14346f27636036ddba2c831e1a11e196d44423d5'), ('bin/shader-replace/a41f0b553a07e79d.compute.dxil', '0b0b34130a9efdc5d92d71e3acf60985fc3c4e5ebfff50ae1e0268642eda2c78'), ('bin/shader-replace/a41f0b553a07e79d.compute.views', 'b89462b632de3dfdbd2ce1eaf51ec9c988575c5ef64745a1d6b38cfdbbcecb87'), ('bin/shader-replace/a74a0746279f960d.compute.dxil', 'c01a6581ac1bb8aeb242d5f60445540a5163bcd39c928f2920be71ca854d919c'), ('bin/shader-replace/a74a0746279f960d.compute.views', 'bcb0bcdc4b73fb4cfd9268c1a4de907394b922de990cf7bafa27958d8b8115fb'), ('bin/shader-replace/a96bb7e19625fc8d.compute.dxil', '091d111db742932ad7d01dced5a832669adc3092dc3082f2ad6a40a04ecc4f98'), ('bin/shader-replace/a96bb7e19625fc8d.compute.views', 'd978574555e3679ccebc4ad9a757836aa928804ee483191085be7b8ec2065361'), ('bin/shader-replace/aeb93e0888250bd3.compute.dxil', 'd7ae005c53c72b0534d3df3460b62bf3745fdcbb238291752010f832940f27c3'), ('bin/shader-replace/aeb93e0888250bd3.compute.views', 'bcb0bcdc4b73fb4cfd9268c1a4de907394b922de990cf7bafa27958d8b8115fb'), ('bin/shader-replace/afeea48bbb9913ad.compute.dxil', '358a7fb703276e91abf008b73746e24b39848b8a0480826742f3ea6a85a0b5dc'), ('bin/shader-replace/afeea48bbb9913ad.compute.views', 'b21b165b9ca974373b70c08573c38ce8457925dccc9e2b7d36a4f23a2dbba610'), ('bin/shader-replace/b0f711280e298008.compute.dxil', '6a407317c2b930628fa21425026644cc0d0dba02ed73f360e2ed525106ade480'), ('bin/shader-replace/b0f711280e298008.compute.views', 'eafd915b372154891e8a8972b04dd6ad5ade03ee151a2ce4d497f86f660d15cb'), ('bin/shader-replace/b1e1f8b58b12a8bb.compute.dxil', '4225c037d3da9a6bacd1f09e491b9d34024b1b4fce4522944bf4e13930323866'), ('bin/shader-replace/b1e1f8b58b12a8bb.compute.views', '75620c505692974a7fe088f78f4034db307c7ccb823477555afd0804a35258d6'), ('bin/shader-replace/b1eb5db361c10621.compute.dxil', '376922a7b24e0776207cd50687d7d7e70a37c714ae9479d0fce0c8c0199b4356'), ('bin/shader-replace/b58eb3ca6ee46427.compute.dxil', '13cdcc45c6f4cf4a9c41562da06d046f705d94d4bd97cfbbd7d912d01dd23c9f'), ('bin/shader-replace/b58eb3ca6ee46427.compute.views', 'ef51106a7e4d434224cbc6ca94d441c1a76a22c0bbd2acdf470e68788b80bc46'), ('bin/shader-replace/b8f3f7979d6bbc50.compute.dxil', 'e94226343b3d829f928b4ffcd83693c5d36508b5304370b3556083a62d2d4f66'), ('bin/shader-replace/b96880482a17f632.compute.dxil', '4700716e8d9f515447b2a701444b5a659ab5815fd9be218b95695ca45afa5c86'), ('bin/shader-replace/be1e7049f0bd75d0.compute.dxil', 'b158c756132736091f6266de2ee9ac544d2899b0fb78a864e75164ac54dfd404'), ('bin/shader-replace/be1e7049f0bd75d0.compute.views', 'a7ba78180833b496085a59299d7b3cc6f94ac833f6e0676cba60761ab9b0f0a4'), ('bin/shader-replace/be59cd593738e557.compute.dxil', '0a3f5386df7b42ac51bab0aae173290630948ab88f190a6fadf5db414f21089f'), ('bin/shader-replace/be59cd593738e557.compute.views', 'a6f86a0caa0f06a5f343daaf510f43aaa47d851f916d8b4c769691174ccdc96a'), ('bin/shader-replace/c07823591d4c66c0.compute.dxil', 'a21339f5de557d740de34cec1420128ad2b34665c1e7477f09f18160fccb2192'), ('bin/shader-replace/c2d3fdeffa839418.compute.dxil', '9164b310e55159117e4ca322e743f4513f7631f6cc6b24b0b54019b28649b525'), ('bin/shader-replace/c2d3fdeffa839418.compute.views', '88de9a33971c12d67111e4393dc358d1195a679b488dc97f37f0bbd1c95dbfc3'), ('bin/shader-replace/c3f65a5eb6b8cbb3.pixel.dxil', '1294af1fc5f21c6b7b3a36aa3f425ce86584d916d1f83138b42573c843471200'), ('bin/shader-replace/c4183d3cbee28e8e.compute.dxil', 'afa6ab64e3ee5e4fd35a66d9cabc379f207cb3b961e4a5bf07dae6025c188ba8'), ('bin/shader-replace/c44697c4f620d86e.compute.dxil', 'b158c756132736091f6266de2ee9ac544d2899b0fb78a864e75164ac54dfd404'), ('bin/shader-replace/c44697c4f620d86e.compute.views', 'a7ba78180833b496085a59299d7b3cc6f94ac833f6e0676cba60761ab9b0f0a4'), ('bin/shader-replace/ca91c1392fd098a4.compute.dxil', 'bba8c1a2b9e0ef678ec204f74a7713d6025a9c3737add3c1c0451188f60bfd72'), ('bin/shader-replace/ca91c1392fd098a4.compute.views', '46791609a63699e676c3c0321528cfdd95d622ed2a736a83b06aac08afa58bde'), ('bin/shader-replace/caf96a3229145fa6.compute.dxil', 'b0bf921d865f3eaae7ff6949a509c6000857ac4a2c044fa4cf54c727614f8402'), ('bin/shader-replace/caf96a3229145fa6.compute.views', '090d63a6dcd101bfc55981abd0f462f12aa185a3f38498c21fdeae2e723f83c3'), ('bin/shader-replace/d3c330847c597f3c.compute.dxil', 'b85b8ca0c4677a13aaf6c15248a152688fd07ff1f03015a108fb295e141baad1'), ('bin/shader-replace/d50c03da6d935d87.compute.dxil', '0d8a7564910d1ff8da66ee7add4cba95a50a5a973097f1b60da4726da7f9cda4'), ('bin/shader-replace/d50c03da6d935d87.compute.views', '501409ad5b1e97399fdf86c1b163e9cfd5fd8c057c6bcae949a1ae6108e5b6ee'), ('bin/shader-replace/d5f6125b52723fc9.compute.dxil', 'bba8c1a2b9e0ef678ec204f74a7713d6025a9c3737add3c1c0451188f60bfd72'), ('bin/shader-replace/d5f6125b52723fc9.compute.views', 'fca72df707d143ab68051297672ab981236d9b47b4ecd957cb1e6ed585835d76'), ('bin/shader-replace/d72397c79be4bd1a.compute.dxil', 'edf05292e066fb1ab5b8074913ca3ada31521f9c93ee79f5eae3a8acdc37e0ef'), ('bin/shader-replace/dbdbf36298727135.compute.dxil', '6c1e23173693af2306e157c6d12ef724358b819f7f049e7359b3a0d7e0368e31'), ('bin/shader-replace/dbdbf36298727135.compute.interface', 'd2a68657eb4e9b034a15b8ee5a6249cd0091ae5d1397d9613e65cc39f8b919e8'), ('bin/shader-replace/dbdbf36298727135.compute.views', '8fc2be7d727c1305401f3636e2af3d63c8bbddba60f74ee2bd6022b780596d08'), ('bin/shader-replace/e4a9f58e3acfcf7b.compute.dxil', '2b083d14b468d2c4d7bc40d24ea756ed14ac9559cef5930ac44229433f648b6b'), ('bin/shader-replace/e8c962358d862e3f.compute.dxil', '18d3507dc7f19f2bf6cfae5e64e0aab7f1c3c55e368b2eb66f1b5938b3487c32'), ('bin/shader-replace/e8c962358d862e3f.compute.views', '35c0ff6f8ec48a7eb8fa82281441a835a5da5e3095049ff4802b1bd0411a3c0f'), ('bin/shader-replace/e9c39e7efe3c508d.compute.dxil', '9606773cc2608126048944efd8c40a340ab8a332a5b2eb9ac40c9b3a1766f4aa'), ('bin/shader-replace/e9c39e7efe3c508d.compute.views', 'c30c2ad58a1892e8745c9b3f8c02b47004a3c4ed7c2d766a2a948559c3a151b7'), ('bin/shader-replace/ecbdc68c0c21db6f.compute.dxil', '0a8850fa2d9f2cb115ecd0d82138f6872566dc97bb74de4791e6805113246005'), ('bin/shader-replace/f22a76fcb967ee59.compute.dxil', '7350f70b97d02e07f93dd505c2f142e1a665c6225df512b13626743dcaa4a8b7'), ('bin/shader-replace/f22a76fcb967ee59.compute.views', '1565712af5fdb73179514b98d63cd0c099867ed5b3f7ba0074bb244fef00bc7f'), ('bin/shader-replace/f607780aa8e502d0.compute.dxil', '86c89d1d0c8776043ff1297347569d2b7ca1fc7f6f7b688fc5db422039975821'), ('bin/shader-replace/f607780aa8e502d0.compute.views', '9ced871622a18c9f3ea08c9330a322e39c6338052072515118bb25d2cbbc5022'), ('bin/shader-replace/f656e96a62bb116b.compute.dxil', '2ff095ec944d5376ad09a6c41124a45d977f68d154177ad1509d0290f2483623'), ('bin/shader-replace/f656e96a62bb116b.compute.views', '4b3bd30493f945082e3d939a41cbc48df9bb8498baca0d91b9f010b3fbe33645'), ('bin/shader-replace/f76abe011ea678b3.compute.dxil', '245f06cd3e9cd173c0118633514b51d198e73c18743254b828a7e2fd71ef078d'), ('bin/shader-replace/f76abe011ea678b3.compute.views', '26b560e741df596114dc81cf5b8374f3226443172b716a143579ac6824868618'), ('bin/shader-replace/fb515ca95d694c18.compute.dxil', 'e4c0cbc115d0df36b58d1b429f4a77cd1ce262d82254d6dea847375ce92ed248'), ('bin/shader-replace/fb515ca95d694c18.compute.views', 'e25e31d21f0e1432138beb36c2fafd4605bbf469c2bfb2d85e0fae2eb1c5e25d'), ('bin/shader-replace/ffd9788ba9fec033.compute.dxil', 'a24fabab7abe1a3db2dc314dd5fce4ddde8912ba7710e11774f1a421720fde39'), ('bin/shader-replace/ffd9788ba9fec033.compute.views', 'c0ef0cc6c2cfc7f986b51f9eb8686889e66981e27eb6959a2fd0b0cc732f6488'), ('bin/shader-replace/heap-2097152/002e93a6cc2aa355.compute.dxil', 'e89f164e40d09b77ee6cdf50824d49572d236a3e7758c3628e4a7ef5b429b949'), ('bin/shader-replace/heap-2097152/02737aba304c298a.compute.dxil', '9a0d157928fcff822987764d10112c6ddb44df9f6b72114e3603a110a037a79d'), ('bin/shader-replace/heap-2097152/07c93bfb77fecebb.compute.dxil', 'fc7fd12708f603cc0ee112ed79fb161d0ddc4f8a81d5390e0334b875839cc9ab'), ('bin/shader-replace/heap-2097152/07fb4c723c4241ed.compute.dxil', 'afd19c172fd377ceccdbae3c499650e92b60fe7d44360f44d160aa2118293df8'), ('bin/shader-replace/heap-2097152/0873f80dd84a3c5c.compute.dxil', 'b7183648eb814be79e48f24e4bef5c391d546c41993bea011933055571f5a42e'), ('bin/shader-replace/heap-2097152/08e50a381bf0a55d.compute.dxil', '30931ebb1258a06e1ab09c2d631eef3091857ec843da575ba5c32ab04de95a44'), ('bin/shader-replace/heap-2097152/0e64f14fae060d04.compute.dxil', '31929896727c9173f54a2f3eac50bcc665b53c786f40aedeae94251eeb155934'), ('bin/shader-replace/heap-2097152/0f9382de73901605.compute.dxil', '5f27d0226f03c19233d617d46b35b9dac4c2880dd3676e0e5a00c1998450c1c0'), ('bin/shader-replace/heap-2097152/0fa0a1fcb90a8d21.compute.dxil', 'd42524d50de90d223d7dfda8f6b3aaf46b8c8fc9f9b2c17cef33ad6db267702e'), ('bin/shader-replace/heap-2097152/1250dc0656b3c091.compute.dxil', 'f4912136d0f7199bb7c26222f5ad1f9db0a176f0e31b80939abb7fb9b4367caa'), ('bin/shader-replace/heap-2097152/136986812880cead.compute.dxil', '61f754185a2f23a755f070fb9e4b9765cb0c95888d1c88333e461d1b1e573c16'), ('bin/shader-replace/heap-2097152/17829ac71aab4e8d.compute.dxil', 'b25e96cb944a920576b68981f0f2fafcace5d9b7ded2ab4fa66c04b514068aa0'), ('bin/shader-replace/heap-2097152/191ecaed66eea3b1.compute.dxil', '650cd4036b4f619f6da04aa835e37af2b23b10ec0a429f27d8e9d809787fbc8f'), ('bin/shader-replace/heap-2097152/1aa247ed3653b616.compute.dxil', '9a92a4f00117d02c29ff9de1e3b42bd7542e20990768b3ef195863f205a53f5d'), ('bin/shader-replace/heap-2097152/1f1fbd86759b3da2.compute.dxil', '09c4b59f1b3560b20829039a5c089dc606f1ad6ecaf764fbe47e9443bbb3f903'), ('bin/shader-replace/heap-2097152/221925bf9ed4e06e.compute.dxil', 'ef7fe616083b4e545a0b69b4ebdd0b35a67526572a31963adfe0b94290fbf8f7'), ('bin/shader-replace/heap-2097152/22f3f0f74693bff9.compute.dxil', '47df0394a06dde1a8e4e5902446bd5b53b10cf3fe23a5fb08853fe71e5c8af14'), ('bin/shader-replace/heap-2097152/2561af9577c47289.compute.dxil', '42f1d19472102cda902fd7c086158dde0cc37c493554667c48582bda20d0c054'), ('bin/shader-replace/heap-2097152/306e8053bb5c7b83.compute.dxil', '99ca4006955de27b1e23fb87639ba2e7f6597937455b8040985265c2100b156b'), ('bin/shader-replace/heap-2097152/32ed072b9f845048.compute.dxil', 'f0f93f142e11fd5b3e4e9f39e969c25b7f0650d45f6c40102e5edb905be04217'), ('bin/shader-replace/heap-2097152/3592426e3e9142d8.compute.dxil', 'c0027c49187b8bf2de5b12e3c1d639f66f4bc2d313c4f083fbb9886f247d7fdc'), ('bin/shader-replace/heap-2097152/36f04a4ed0ad1d9b.compute.dxil', 'cfc95fa43fb8266ec149e3290addb83763c92e74aa30e6b55a512579ee04ff55'), ('bin/shader-replace/heap-2097152/381ef16494cc782d.compute.dxil', '52b03d4b418c94391467a8555e28cac250ff4ec5168e20e342550296d2405d20'), ('bin/shader-replace/heap-2097152/3adb6fc86da11a5b.compute.dxil', '9786d7c35b130cfe343e12af1b545da8afbd2c4ea6378f2e70c4675c7f8fbde8'), ('bin/shader-replace/heap-2097152/3d121c93c7f9a057.compute.dxil', '5338e2fed12f9425afeadf5902e8b2f462e98c538bb246f9ff31ef55b7ef2be7'), ('bin/shader-replace/heap-2097152/41d9434155880e8a.compute.dxil', 'e7042969d56108262954765b0d01626b1275065d58317c62afae497cf76faf08'), ('bin/shader-replace/heap-2097152/43ce3255529b200a.compute.dxil', 'fa8983f9017fabd88269ff440cde6e0b377246e2ce7a3511345dee6080c350d9'), ('bin/shader-replace/heap-2097152/47c46db387f30d7e.compute.dxil', 'd8ac22d96a862e4a3525e69d112529e59c313a1e9756e1dd642d5c01f358a916'), ('bin/shader-replace/heap-2097152/4e816e1ef600ddcf.compute.dxil', '076a88c8c28291f80230d29ddc6e416d3fce640d364f88b5f337b531be6bc775'), ('bin/shader-replace/heap-2097152/51ada146938b49a2.compute.dxil', '1f6e53107e0b3de4bfa33a0313e60e308c0416d9709e88ae8cdde60e46c321d7'), ('bin/shader-replace/heap-2097152/534b3645dd344ab2.compute.dxil', '4b4da7f32bdb579629e67c1a859b181f201df31e60a1a812a9393d73ff0e0379'), ('bin/shader-replace/heap-2097152/559d9f0184e15fe3.compute.dxil', '7529c0940980f07503f4183356365a103686bdbd8f43a583682bbc18584af3ca'), ('bin/shader-replace/heap-2097152/5f13c9550dc4ab39.compute.dxil', '9642d301de535decf4d990db70d004d195a125f2973b88fc4e4cac2a9c66c3c7'), ('bin/shader-replace/heap-2097152/645f920002a6a43f.compute.dxil', '8d215bfed80b1b0dedec7cd2944abb491c9c8cd16f6f99dce27327acbf285dd1'), ('bin/shader-replace/heap-2097152/6871d6e4b3ac9a10.compute.dxil', 'f067be8d642dfda272ed062325946d7a0bee5155365ecf68906b4585fa3d44e1'), ('bin/shader-replace/heap-2097152/693d1d787d4a22eb.compute.dxil', '6c65ba1d0bb4f6f4c71443e463905022b0a68a25f54ee4fa8033210a49b7e66e'), ('bin/shader-replace/heap-2097152/6d7fe7745ab9c6d8.compute.dxil', '4ecad9c4a70639ef24ff0ab5c51e1cac81844f9b5c72e421d657982ee694e008'), ('bin/shader-replace/heap-2097152/7c1419b5888b6d38.compute.dxil', 'c04a6b9d80c31ddaabb544a4ef3ba233b846ef7a01eec99229b3d3cbecc99541'), ('bin/shader-replace/heap-2097152/7c649c422f6208e4.pixel.dxil', 'aab5f9c6e057667dcc72291e819e4d50bc461e50067d7d75616010186f8798f1'), ('bin/shader-replace/heap-2097152/7ec122fc9eedf367.compute.dxil', '508445ced3559e3be799e94dbadd98e24f33ea28fb857f2045cc30823ed41890'), ('bin/shader-replace/heap-2097152/813783478ebb80e6.compute.dxil', '09952ddba367794a5f004bf4118a33649a436ff929ab47353f9d83a21078932e'), ('bin/shader-replace/heap-2097152/881646f629ed5b13.compute.dxil', '05dee8bd9565e6db411b526bc4df03e89d9c2985e307ce231d59ef2290534e7a'), ('bin/shader-replace/heap-2097152/8e5d070d8d4793ea.compute.dxil', '178b1b25db3880ef92f922aac27378b2530d42179d4cb0666990f3cd5fa7b85d'), ('bin/shader-replace/heap-2097152/926c46bab3b86bd6.compute.dxil', 'e6d31be0f0c6f4f8852b8fa071a9fb0dbd98715485493ace09f1d779c4047e7e'), ('bin/shader-replace/heap-2097152/96ccb14ef981fd85.compute.dxil', '98c61744b32f0edff1b7e9939340027df5f7d93987e981511bbc66d0b07816b0'), ('bin/shader-replace/heap-2097152/9701445db7a7e2f9.compute.dxil', '968a0b2b285e4c08520138bb92fada6f4974e1a1e49f69c77d9f079879742eb5'), ('bin/shader-replace/heap-2097152/9ac4b1d124bf5473.compute.dxil', '53f19be021f69740275e7f36a56afea6f4422670232e1feb6d237398bc2e79ba'), ('bin/shader-replace/heap-2097152/9ad3577822ed8af2.compute.dxil', 'cb58d72c740cf015302e99145502aa41a5a9e81d8e8392b731b283bcddae1d03'), ('bin/shader-replace/heap-2097152/a10179ab7eda0dc3.compute.dxil', 'c7d2beca3fdc6b5fb3cdb3810a4d5f5a9904334e703fbe032bcda627fd7a8ee1'), ('bin/shader-replace/heap-2097152/a1b20bc47e3c9597.compute.dxil', 'edc243e60fcb12538037a81a6e7e77bb804104f583882465c36ab87ba64e56b4'), ('bin/shader-replace/heap-2097152/a1bf269d5b19f025.compute.dxil', '0b0ceb2ba42ba2003cb5d4af0c78ee4b14ba517e1f9de718488fe4ae4d76e29e'), ('bin/shader-replace/heap-2097152/a41f0b553a07e79d.compute.dxil', 'b1131d067dfa16a3ab3606518e05af8f95d25c03abdab479c29097bddad360be'), ('bin/shader-replace/heap-2097152/a74a0746279f960d.compute.dxil', '028e69783f84c84d1aea4f8bcc9f57cbacc3076d29a7720a9db299b6246c32aa'), ('bin/shader-replace/heap-2097152/a96bb7e19625fc8d.compute.dxil', '36e6a455654d762407a8a76ce05c5debc0db6310cdfedd8c9b3f9c4c3171571d'), ('bin/shader-replace/heap-2097152/aeb93e0888250bd3.compute.dxil', '60df2a6184b2234b6d6a223aacf4bbdd8017714ebc3335f46e43a2de39aa1029'), ('bin/shader-replace/heap-2097152/afeea48bbb9913ad.compute.dxil', '0f07a270b88510f881e2ad4f663e980c1c8a211dfc701bc90130fcadce8f4189'), ('bin/shader-replace/heap-2097152/b0f711280e298008.compute.dxil', '722e875d6fb7b6a578ac19d6b21b207fdcf27b3194d7603b28c7a9b54ce0d180'), ('bin/shader-replace/heap-2097152/b1e1f8b58b12a8bb.compute.dxil', '6cfe403cdfc470dd527ac9a965e9189221a1aa77110b4809809d8fd83d6d9214'), ('bin/shader-replace/heap-2097152/b1eb5db361c10621.compute.dxil', 'd78b82f5a8bf1de6b338c1772f4212da1c0b8abdbf572ae09b306116e96c6f43'), ('bin/shader-replace/heap-2097152/b58eb3ca6ee46427.compute.dxil', 'b25f8438a879b2779c728f66c24c859c7c33754738626264c97214dab9816563'), ('bin/shader-replace/heap-2097152/b8f3f7979d6bbc50.compute.dxil', '28c2cce78829cfb3bc112e7d0a9187837c4cbba16d9a0a06d688036656a6fab7'), ('bin/shader-replace/heap-2097152/b96880482a17f632.compute.dxil', '0106c153a33aff3cf430b5114a9b67281024e15831b8d1b75c7b50df5feecbc6'), ('bin/shader-replace/heap-2097152/be1e7049f0bd75d0.compute.dxil', 'eabda248f4f594cfd739c9dcd6bae89a90bcb65f3bb11c3a389c438a167389c5'), ('bin/shader-replace/heap-2097152/be59cd593738e557.compute.dxil', '0c8fd431bcdd8c36aec5135274d1928f5206238babaefd3d15950e46b6ae2b16'), ('bin/shader-replace/heap-2097152/c07823591d4c66c0.compute.dxil', 'cbdf4261d427c763ef6cf82abca2ec28f43bec9ba8352194e756f7db2c88de91'), ('bin/shader-replace/heap-2097152/c2d3fdeffa839418.compute.dxil', '3ab7d3c6fea3d2c9fc4ad5db69ec98984e517ef0f9d801071507ca9f0b35ed95'), ('bin/shader-replace/heap-2097152/c3f65a5eb6b8cbb3.pixel.dxil', '0e79b5585da0a69dd321153181484b07c7507bb2c2813f4f2fdde95535d8742d'), ('bin/shader-replace/heap-2097152/c4183d3cbee28e8e.compute.dxil', '9d1f2fa14ae67e62100ce75e0f74b3c20597a7cb975267c0b72d224b226fa002'), ('bin/shader-replace/heap-2097152/c44697c4f620d86e.compute.dxil', 'eabda248f4f594cfd739c9dcd6bae89a90bcb65f3bb11c3a389c438a167389c5'), ('bin/shader-replace/heap-2097152/ca91c1392fd098a4.compute.dxil', '0ad77acc565233c06b24fe578efbf44f2a6a4a861f42a2f792016d7672440a92'), ('bin/shader-replace/heap-2097152/caf96a3229145fa6.compute.dxil', 'db4956dc87460b9861cd07b6f0d6a836d40a8e682e92be1cb4b5a6a1df8d15c5'), ('bin/shader-replace/heap-2097152/d3c330847c597f3c.compute.dxil', '1ce4854dbab8f058e90fa8df8216c7b692f8e3cc1800d712acf04924c140e52a'), ('bin/shader-replace/heap-2097152/d50c03da6d935d87.compute.dxil', '13612479224a76901948daa143ea7aa0a8dd0d75e37d35c8b5ffbaf0c8663bcc'), ('bin/shader-replace/heap-2097152/d5f6125b52723fc9.compute.dxil', '0ad77acc565233c06b24fe578efbf44f2a6a4a861f42a2f792016d7672440a92'), ('bin/shader-replace/heap-2097152/d72397c79be4bd1a.compute.dxil', '3add24311f629bdca8e6513bf4da49ce3d983ce1a602318918483a78e487381a'), ('bin/shader-replace/heap-2097152/dbdbf36298727135.compute.dxil', '072bc0b860caf968f352d57e021ede4d38923b3d3db27c3b938027c82eda6731'), ('bin/shader-replace/heap-2097152/e4a9f58e3acfcf7b.compute.dxil', 'cd2bf87482f37bacce9952777b0576fc18218e8c6ddc85506e4c2a86c96fffc8'), ('bin/shader-replace/heap-2097152/e8c962358d862e3f.compute.dxil', '5414bd2cde5665a2357b4a1ef2df1c5686a4b7030380111aeed55e1e874aa6fc'), ('bin/shader-replace/heap-2097152/e9c39e7efe3c508d.compute.dxil', '6a6fef87e068265bb91e018120cb871c4605f2d0782e4f161499cb7aef6d6ef8'), ('bin/shader-replace/heap-2097152/ecbdc68c0c21db6f.compute.dxil', '1be90768ae675b4e499b49b181dda168fb93ba6a91f06bb5da55c1a4ebf737f7'), ('bin/shader-replace/heap-2097152/f22a76fcb967ee59.compute.dxil', '824b860efa0d3a798e8fd23e24189d6533810d604fbac20e2d68558f3d11594c'), ('bin/shader-replace/heap-2097152/f607780aa8e502d0.compute.dxil', 'f9ec9ce63a9e724a18f936bed10cd006706abb6c5d8963a16e43436b0c46dc90'), ('bin/shader-replace/heap-2097152/f656e96a62bb116b.compute.dxil', 'a125a8fca7b445a9a1e3c8298c4d58df37cb946a1276e8e3e0427de20e67e7f6'), ('bin/shader-replace/heap-2097152/f76abe011ea678b3.compute.dxil', '5f27d0226f03c19233d617d46b35b9dac4c2880dd3676e0e5a00c1998450c1c0'), ('bin/shader-replace/heap-2097152/fb515ca95d694c18.compute.dxil', '531e5f4b80c72d19fcb5be7578d8123035a43181423ff348c77ac22b3d8b87cd'), ('bin/shader-replace/heap-2097152/ffd9788ba9fec033.compute.dxil', '79c3f6acad737da37112fde91c9fdba4163636c9dde96f7d9f13c1ac77ab8008'), ('bin/shader-replace/nvidia-od/191ecaed66eea3b1.compute.dxil', '872a4ab22ce0bf38a42fa9918003ba2f5c50282ed4cb8379e471f4e1a26077ad'), ('bin/shader-replace/nvidia-od/heap-2097152/191ecaed66eea3b1.compute.dxil', '98d77a2376cbd4266f95d2cadcb2dc37255992bae8dd1d1cebdbfd5b6be8b4d7')]
API = "https://api.github.com/repos/larpcity/larp/releases"
RELEASE = "https://github.com/larpcity/larp/releases/download/"
ZIP_LIMIT = 512 * 1024**2

RC131_3_COMPANIONS = [('bin/shader-replace/002e93a6cc2aa355.compute.dxil', '3607d118f1ec7dbca01d3253e265871f09650cb93a8d7aa58032a3d94e1d6e13'), ('bin/shader-replace/002e93a6cc2aa355.compute.interface', '1d48092f7ddacfac7162f30d7f12e4801a52840c5072d732af0931e748c80908'), ('bin/shader-replace/002e93a6cc2aa355.compute.views', '7126f85a9f064e7dccc50e3bb2ebbce23331ecee544da7cb6b2c5ff1f0e739bb'), ('bin/shader-replace/02737aba304c298a.compute.dxil', '55df5177b7287b24f78c6d52779c64f86e9a5af8afc131bcc6bef3568c3a71d0'), ('bin/shader-replace/02737aba304c298a.compute.views', '877c95c95cdf63b96a6f7a9369f70e439598fe886a46930c163bd4e344c05c1c'), ('bin/shader-replace/07c93bfb77fecebb.compute.dxil', '0b6c5ca7eba9a46e7e7125f22d50e9d0c33c5f1f8e3508e1172bdb624444c536'), ('bin/shader-replace/07c93bfb77fecebb.compute.interface', 'f075e8bae00fd0f80d636bb15bf5c68c0ea430870de2efdfc5ce2fcf6fff67c3'), ('bin/shader-replace/07c93bfb77fecebb.compute.views', '73129455323847d38a3d3d6e7b79b5e841417beaf42933924bacb4298f336391'), ('bin/shader-replace/07fb4c723c4241ed.compute.dxil', '8ae63951d61f2ad73d8bbc4846c423971399adc78be270a053d4c192c9bd32f7'), ('bin/shader-replace/0873f80dd84a3c5c.compute.dxil', 'ff9217f80f3a8e83963dfe97405b28dd0fca5fb259f1c2b2a9747a40251ef995'), ('bin/shader-replace/0873f80dd84a3c5c.compute.views', '3d6eeba8a1ab25a37a93877f12d2abe8bf2e5465a24ad2bb7d787597a8197656'), ('bin/shader-replace/08e50a381bf0a55d.compute.dxil', 'c8ddd30714d2affa6bc2e647865cbb2afa3d39b2d3fd28bc3f4fb5ad020a9c50'), ('bin/shader-replace/08e50a381bf0a55d.compute.views', 'bffc79f1ff487e6dc688aed8c5eec8148b18389bd6a3385b14e075730956fb8a'), ('bin/shader-replace/0e64f14fae060d04.compute.dxil', '471ab9cf66f1e6853e7a06eaaa23ac45d9875efd18bffe59753172adf7af9359'), ('bin/shader-replace/0e64f14fae060d04.compute.interface', '6c1730e02e084751a8e948605ee01fc74906234b8651b189ded108857b2e9f09'), ('bin/shader-replace/0e64f14fae060d04.compute.views', '5312edea3305fcc21165bee3dec7f9f8ace21897573f022766e16e78ec945c15'), ('bin/shader-replace/0f9382de73901605.compute.dxil', '245f06cd3e9cd173c0118633514b51d198e73c18743254b828a7e2fd71ef078d'), ('bin/shader-replace/0f9382de73901605.compute.views', 'fc87b032423b103b21b45605e9016f95818075f9f88d8a8988c86debd7abd273'), ('bin/shader-replace/0fa0a1fcb90a8d21.compute.dxil', '33ee54744592e2e25406713011336b19707826abb1d9b9368790a784aef71b74'), ('bin/shader-replace/0fa0a1fcb90a8d21.compute.views', 'b53ca1d46d93935af99bc2546eb26e808c3d7d531e00f7fda4f7da682762cdfb'), ('bin/shader-replace/1250dc0656b3c091.compute.dxil', '09c6bece9fc8964562ddc60e0bc5dd5f40668d69a0c964bcae8611fd97a9e692'), ('bin/shader-replace/1250dc0656b3c091.compute.views', '2f3cfc3457fca89e447a4d5699b0f5c7e7948cc7f3088dea93697047c05056fd'), ('bin/shader-replace/136986812880cead.compute.dxil', 'c65809a18dc9f207d1a736ee97da43c02323ee42a5159625dcbf0954b3a33a8a'), ('bin/shader-replace/17829ac71aab4e8d.compute.dxil', 'd6c7e7e9eb4b42d3c0fc54535b06c6858da0fbf09bf092bd3d59793c3c89b854'), ('bin/shader-replace/17829ac71aab4e8d.compute.views', '7bb487730bb950575d38746ffb8f4e572831a30d0ed40f514c53f6cac51c47b3'), ('bin/shader-replace/191ecaed66eea3b1.compute.dxil', '90d431074ef50c8092ba02fce3b744311720097c9e6c5151388a17e8147c7618'), ('bin/shader-replace/1aa247ed3653b616.compute.dxil', '390ffec10220d516bfd2aa332ad335ef0f5f6582a26103cc7ea283abb41088c7'), ('bin/shader-replace/1f1fbd86759b3da2.compute.dxil', '07cd9893a35443cd248bd736e6185b9f806dd7bc7b1cdf91b6255e3fb276dcdd'), ('bin/shader-replace/221925bf9ed4e06e.compute.dxil', 'b206e232646a3bae2d6d68ae56d5896455e24d210504d87f9ce78779164ae191'), ('bin/shader-replace/221925bf9ed4e06e.compute.views', '2a0ecaa86cd4df8c4137b1324b4a79e250f4e1b2e5676fff6e16de41ccbbac05'), ('bin/shader-replace/22f3f0f74693bff9.compute.dxil', 'cbf87b8056650ec568b2bf112c1c50678d9d8bdfc16823ee108492ce5d276493'), ('bin/shader-replace/22f3f0f74693bff9.compute.views', 'e45bc155913b06ad959604772748922894ed611a430f1bec46feeef4ca81eccf'), ('bin/shader-replace/2561af9577c47289.compute.dxil', 'e23b8ceb1be7337e717ebf50f3f2eb07f9244efb3b44743f1d5f82c56124b25d'), ('bin/shader-replace/306e8053bb5c7b83.compute.dxil', '3d32291bd41dc1ea0b21fe9a942aa160ef3c37c2b64000549aa2c577e8ae66cc'), ('bin/shader-replace/306e8053bb5c7b83.compute.views', 'f3ad218639a6aad1a8110a4f27006ce13f083bad981818e0b0377a8d49ab2b23'), ('bin/shader-replace/32ed072b9f845048.compute.dxil', 'c719c2b7c52e80d8f340e22bf307481313489c650272b9648174213fbc392623'), ('bin/shader-replace/32ed072b9f845048.compute.views', 'd913c2d182243a86697638bccffd4e40758be4360444768a9152bdd06361fd06'), ('bin/shader-replace/3592426e3e9142d8.compute.dxil', '455309228016c35c9101bc9e682d1d818a4fdbe5e0fc9a34295f7a72a9cdda8d'), ('bin/shader-replace/3592426e3e9142d8.compute.views', 'ef51106a7e4d434224cbc6ca94d441c1a76a22c0bbd2acdf470e68788b80bc46'), ('bin/shader-replace/36f04a4ed0ad1d9b.compute.dxil', '06fe2e072bf3cfffea1b5dc6fbe58f18d4649363571ec1df9f1dd73756f29f75'), ('bin/shader-replace/36f04a4ed0ad1d9b.compute.views', '7d23429092f44a34548ea7896c60b10db63a38acf41884b1f19c1b79c105e2cf'), ('bin/shader-replace/381ef16494cc782d.compute.dxil', '2aa3610ef5f01508c7b57f602e6721bc9207baeb650f4ba7062437cf77d9c4ef'), ('bin/shader-replace/381ef16494cc782d.compute.views', 'e0587003be55432308f06ff4043d1c93174446c5938a08c7932a9a1da9b3e260'), ('bin/shader-replace/3adb6fc86da11a5b.compute.dxil', '58730bd9133b1bbb3c2ccbdba1cf6b7f7e676451b61d008808249aad572b4a00'), ('bin/shader-replace/3adb6fc86da11a5b.compute.views', '38ea977e8549d83e71b7aabacd7689a621fb180e33ca112d311fd536112090b3'), ('bin/shader-replace/3d121c93c7f9a057.compute.dxil', '6486417d159ee8fe2df29dcfd928c9462a9abc3e5652ced67346e68e653cfb17'), ('bin/shader-replace/3d121c93c7f9a057.compute.views', '39b1371c4493b018e14ecbbd2ff75e078da5656bcf1cf88e771899b534ea5d15'), ('bin/shader-replace/41d9434155880e8a.compute.dxil', '0ef94978125df69f21a802aaee11abc3ee2751d071c8d38f92baf7c8a70d32a7'), ('bin/shader-replace/41d9434155880e8a.compute.views', 'c759c0fa0ba6fc056f8573176b3271844c9d38b0799d40627e921e394a871bda'), ('bin/shader-replace/43ce3255529b200a.compute.dxil', 'e204bbceb1154e506ed39e334cf31b02415cdde3e6d8fffc1d5c59e132cdb13f'), ('bin/shader-replace/43ce3255529b200a.compute.views', 'e16d4b6d9b6f933e4adc3e728f59c208b6e1a345410972dd846021292d2ca3c5'), ('bin/shader-replace/47c46db387f30d7e.compute.dxil', 'e28e6b6169e2e85414b4eb10ef91dde3a0710e4cdae9e6f9da2164a749942de2'), ('bin/shader-replace/47c46db387f30d7e.compute.views', '8a89cb407d20fccec866b7b1df8ff997a4498619b8cf363cdcfa4e2e435b7c09'), ('bin/shader-replace/4e816e1ef600ddcf.compute.dxil', 'cc97e463576fbe09a1e47a5b781d1917d6cc6fb597c89231e9acc285b7072ce6'), ('bin/shader-replace/4e816e1ef600ddcf.compute.views', '6395f1a1c9fdeb8ee5bb9c76e8d90a10f74b9d63c0360a5978ed3a53b11d8c28'), ('bin/shader-replace/51ada146938b49a2.compute.dxil', '8def4dcc1421470cc064c67917b4beb84ee9fe94b2e8e41e70d68e8fc37dc278'), ('bin/shader-replace/51ada146938b49a2.compute.views', '3d6eeba8a1ab25a37a93877f12d2abe8bf2e5465a24ad2bb7d787597a8197656'), ('bin/shader-replace/534b3645dd344ab2.compute.dxil', '7543b79118175c5de3eb714a8b8961dd5ec4ba74bab5b15b1615807c6dffcdfe'), ('bin/shader-replace/534b3645dd344ab2.compute.views', 'd3d8acbaff7af277f5d0b1bae6ae85a88b1fa298cee556bc839ee96e7387ccc3'), ('bin/shader-replace/559d9f0184e15fe3.compute.dxil', 'd3d3f7f2f7fcc10c2b9e54a130c24ffbb4f07153f9531cf86aea8dc880cc80f4'), ('bin/shader-replace/559d9f0184e15fe3.compute.views', 'db10a48d6a086b51257543c7d3d2da86e28c138125ab7ceb1859ca92b31fb7b6'), ('bin/shader-replace/5f13c9550dc4ab39.compute.dxil', '4541f55c5ff6d55f53e980c4e4c333eb46e1ca7a9270592526fb55e2fe70ed28'), ('bin/shader-replace/5f13c9550dc4ab39.compute.views', 'f1903fdc38e9a6facfbe02204bc8f6924651508acbf4b20beeb786a6a24b726e'), ('bin/shader-replace/645f920002a6a43f.compute.dxil', 'b8330d96ebd02f4db48f23c7fb91d496b8bed834c3e0f747fada7ea87e85f847'), ('bin/shader-replace/645f920002a6a43f.compute.views', '1f85d50d059838331326db437973151d08f2c38c06f85f00938ef58c51c0970d'), ('bin/shader-replace/6871d6e4b3ac9a10.compute.dxil', '28fbe937ffe9a1255f38879bdb0d5c1b95c0e57c2b9ada7afdb9860f5f2b300b'), ('bin/shader-replace/693d1d787d4a22eb.compute.dxil', '0bce52606e8c94c54cb588022e1d28e02e51b0a2d5565e7cbe824bf252260397'), ('bin/shader-replace/693d1d787d4a22eb.compute.views', '682e4e34d150c0028d266860a2f601e2c487b8598e93676371ccc8ec6546fd96'), ('bin/shader-replace/6d7fe7745ab9c6d8.compute.dxil', '3e7d5b6aca04d6c3cc9e782e933e095b3f27856a54a1ace979e09cffc5ee2a48'), ('bin/shader-replace/6d7fe7745ab9c6d8.compute.views', 'ac1d543e36c1e554482959087b2e367f8136394d2b7c2c1e0b35d5b323d24ad7'), ('bin/shader-replace/7c1419b5888b6d38.compute.dxil', 'c0d5cf7eb3808ba6cda2b64f5481c95a707ed3c3fdfe6252c50737e9d066a7eb'), ('bin/shader-replace/7c649c422f6208e4.pixel.dxil', '179908c57c02092b15cdf4ba18e6cece23ad80445f627b38c6e5744e3be0a866'), ('bin/shader-replace/7ec122fc9eedf367.compute.dxil', 'a3a8c78593d793cb73be91f7343716ef8d37c4acc3c76dffef607fc6dcd99ed5'), ('bin/shader-replace/7ec122fc9eedf367.compute.views', '57617723f910e011eba98652829bc17e23253fce4e69a800bcd22895841fc27b'), ('bin/shader-replace/813783478ebb80e6.compute.dxil', '0b4682945ccb665ccf62921681039ccf38a59bf30a4cb5f80a43549ef4547c14'), ('bin/shader-replace/813783478ebb80e6.compute.views', 'd81c1849900a9777cb9f8caebf042117d74818e1e19153d63e834d98acc1ca68'), ('bin/shader-replace/881646f629ed5b13.compute.dxil', 'b126670f616848b4a90512976f66471f076929f81adce4a709ba97014f5bea03'), ('bin/shader-replace/881646f629ed5b13.compute.views', '5427b56c951ebe9845073ddd634de502a206257fed4aefb63c590e8769adab5b'), ('bin/shader-replace/8e5d070d8d4793ea.compute.dxil', 'c7b3512575495ff6f292166734aa94ec32fee6633c6e2aaef6ece7667e1a06cb'), ('bin/shader-replace/8e5d070d8d4793ea.compute.views', 'e015b0b586be0d04af7dc5b7ca47a604dda085d17eebb0e0d463b54efbbc4a77'), ('bin/shader-replace/926c46bab3b86bd6.compute.dxil', 'eeaafcc5fe45bf3b918fcaab3e3d0345702c178fa9ec69b949f2c732b98ce55b'), ('bin/shader-replace/96ccb14ef981fd85.compute.dxil', '45b14a0f9bb1749fedb2226b18afbefabe55d3766c98d993f94bd09e6e8f45b1'), ('bin/shader-replace/96ccb14ef981fd85.compute.interface', '9149dad9066035885aa97213f3d0e42ce5d48ee798a0b89686e8ae928f9842b6'), ('bin/shader-replace/96ccb14ef981fd85.compute.views', '02ce8ca6372d63d428ff9e2c26f447514c62137041c8e04a74a7b89f24681280'), ('bin/shader-replace/9701445db7a7e2f9.compute.dxil', '8813719017ee85bc72678144520b94a73d4d9d899e241702a96c0f8b18498fbf'), ('bin/shader-replace/9701445db7a7e2f9.compute.views', '9294c3485e21560c4508dea3087131c787e67404b244c06a5b22f47a2e2c266e'), ('bin/shader-replace/9ac4b1d124bf5473.compute.dxil', 'b243b6103925c226aa09e83946b0a7d5ea230dc51b28acf11709f0d3f918d62b'), ('bin/shader-replace/9ac4b1d124bf5473.compute.views', 'a1d61aee22cdf8252290c2ff1b55ef5fa7d313065f90048641194412848888f3'), ('bin/shader-replace/9ad3577822ed8af2.compute.dxil', '1585260e9e793e02d6b29d75c17c0546d81a45f5f5fdb82ec9e98cdcfef33782'), ('bin/shader-replace/9ad3577822ed8af2.compute.views', 'a5b50ae1e3c75ac7b9b39d26b3af426399300f4b3cb539b5d2d0cfc5dda9de51'), ('bin/shader-replace/a10179ab7eda0dc3.compute.dxil', 'fc6f16139518ab1e2805c687b62091341d1b3d895373797efd0640697872fd09'), ('bin/shader-replace/a1b20bc47e3c9597.compute.dxil', '91467bd956487dd291da568f408016cf8ce2eb9898902e174c1176e388ef6e8e'), ('bin/shader-replace/a1b20bc47e3c9597.compute.views', 'da9e937f22ae0d36e37f3c0269be7a1b117fc06308eb9a8ca7c96c852d722842'), ('bin/shader-replace/a1bf269d5b19f025.compute.dxil', '27a395fe3ddcc7129e8ae51d14346f27636036ddba2c831e1a11e196d44423d5'), ('bin/shader-replace/a41f0b553a07e79d.compute.dxil', '0b0b34130a9efdc5d92d71e3acf60985fc3c4e5ebfff50ae1e0268642eda2c78'), ('bin/shader-replace/a41f0b553a07e79d.compute.views', 'b89462b632de3dfdbd2ce1eaf51ec9c988575c5ef64745a1d6b38cfdbbcecb87'), ('bin/shader-replace/a74a0746279f960d.compute.dxil', 'c01a6581ac1bb8aeb242d5f60445540a5163bcd39c928f2920be71ca854d919c'), ('bin/shader-replace/a74a0746279f960d.compute.views', 'bcb0bcdc4b73fb4cfd9268c1a4de907394b922de990cf7bafa27958d8b8115fb'), ('bin/shader-replace/a96bb7e19625fc8d.compute.dxil', '091d111db742932ad7d01dced5a832669adc3092dc3082f2ad6a40a04ecc4f98'), ('bin/shader-replace/a96bb7e19625fc8d.compute.views', 'd978574555e3679ccebc4ad9a757836aa928804ee483191085be7b8ec2065361'), ('bin/shader-replace/aeb93e0888250bd3.compute.dxil', 'd7ae005c53c72b0534d3df3460b62bf3745fdcbb238291752010f832940f27c3'), ('bin/shader-replace/aeb93e0888250bd3.compute.views', 'bcb0bcdc4b73fb4cfd9268c1a4de907394b922de990cf7bafa27958d8b8115fb'), ('bin/shader-replace/afeea48bbb9913ad.compute.dxil', '358a7fb703276e91abf008b73746e24b39848b8a0480826742f3ea6a85a0b5dc'), ('bin/shader-replace/afeea48bbb9913ad.compute.views', 'b21b165b9ca974373b70c08573c38ce8457925dccc9e2b7d36a4f23a2dbba610'), ('bin/shader-replace/b0f711280e298008.compute.dxil', '6a407317c2b930628fa21425026644cc0d0dba02ed73f360e2ed525106ade480'), ('bin/shader-replace/b0f711280e298008.compute.views', 'eafd915b372154891e8a8972b04dd6ad5ade03ee151a2ce4d497f86f660d15cb'), ('bin/shader-replace/b1e1f8b58b12a8bb.compute.dxil', '4225c037d3da9a6bacd1f09e491b9d34024b1b4fce4522944bf4e13930323866'), ('bin/shader-replace/b1e1f8b58b12a8bb.compute.views', '75620c505692974a7fe088f78f4034db307c7ccb823477555afd0804a35258d6'), ('bin/shader-replace/b1eb5db361c10621.compute.dxil', '376922a7b24e0776207cd50687d7d7e70a37c714ae9479d0fce0c8c0199b4356'), ('bin/shader-replace/b58eb3ca6ee46427.compute.dxil', '13cdcc45c6f4cf4a9c41562da06d046f705d94d4bd97cfbbd7d912d01dd23c9f'), ('bin/shader-replace/b58eb3ca6ee46427.compute.views', 'ef51106a7e4d434224cbc6ca94d441c1a76a22c0bbd2acdf470e68788b80bc46'), ('bin/shader-replace/b8f3f7979d6bbc50.compute.dxil', 'e94226343b3d829f928b4ffcd83693c5d36508b5304370b3556083a62d2d4f66'), ('bin/shader-replace/b96880482a17f632.compute.dxil', '4700716e8d9f515447b2a701444b5a659ab5815fd9be218b95695ca45afa5c86'), ('bin/shader-replace/be1e7049f0bd75d0.compute.dxil', 'b158c756132736091f6266de2ee9ac544d2899b0fb78a864e75164ac54dfd404'), ('bin/shader-replace/be1e7049f0bd75d0.compute.views', 'a7ba78180833b496085a59299d7b3cc6f94ac833f6e0676cba60761ab9b0f0a4'), ('bin/shader-replace/be59cd593738e557.compute.dxil', '0a3f5386df7b42ac51bab0aae173290630948ab88f190a6fadf5db414f21089f'), ('bin/shader-replace/be59cd593738e557.compute.views', 'a6f86a0caa0f06a5f343daaf510f43aaa47d851f916d8b4c769691174ccdc96a'), ('bin/shader-replace/c07823591d4c66c0.compute.dxil', 'a21339f5de557d740de34cec1420128ad2b34665c1e7477f09f18160fccb2192'), ('bin/shader-replace/c2d3fdeffa839418.compute.dxil', '9164b310e55159117e4ca322e743f4513f7631f6cc6b24b0b54019b28649b525'), ('bin/shader-replace/c2d3fdeffa839418.compute.views', '88de9a33971c12d67111e4393dc358d1195a679b488dc97f37f0bbd1c95dbfc3'), ('bin/shader-replace/c3f65a5eb6b8cbb3.pixel.dxil', '1294af1fc5f21c6b7b3a36aa3f425ce86584d916d1f83138b42573c843471200'), ('bin/shader-replace/c4183d3cbee28e8e.compute.dxil', 'afa6ab64e3ee5e4fd35a66d9cabc379f207cb3b961e4a5bf07dae6025c188ba8'), ('bin/shader-replace/c44697c4f620d86e.compute.dxil', 'b158c756132736091f6266de2ee9ac544d2899b0fb78a864e75164ac54dfd404'), ('bin/shader-replace/c44697c4f620d86e.compute.views', 'a7ba78180833b496085a59299d7b3cc6f94ac833f6e0676cba60761ab9b0f0a4'), ('bin/shader-replace/ca91c1392fd098a4.compute.dxil', 'bba8c1a2b9e0ef678ec204f74a7713d6025a9c3737add3c1c0451188f60bfd72'), ('bin/shader-replace/ca91c1392fd098a4.compute.views', '46791609a63699e676c3c0321528cfdd95d622ed2a736a83b06aac08afa58bde'), ('bin/shader-replace/caf96a3229145fa6.compute.dxil', 'b0bf921d865f3eaae7ff6949a509c6000857ac4a2c044fa4cf54c727614f8402'), ('bin/shader-replace/caf96a3229145fa6.compute.views', '090d63a6dcd101bfc55981abd0f462f12aa185a3f38498c21fdeae2e723f83c3'), ('bin/shader-replace/d3c330847c597f3c.compute.dxil', 'b85b8ca0c4677a13aaf6c15248a152688fd07ff1f03015a108fb295e141baad1'), ('bin/shader-replace/d50c03da6d935d87.compute.dxil', '0d8a7564910d1ff8da66ee7add4cba95a50a5a973097f1b60da4726da7f9cda4'), ('bin/shader-replace/d50c03da6d935d87.compute.views', '501409ad5b1e97399fdf86c1b163e9cfd5fd8c057c6bcae949a1ae6108e5b6ee'), ('bin/shader-replace/d5f6125b52723fc9.compute.dxil', 'bba8c1a2b9e0ef678ec204f74a7713d6025a9c3737add3c1c0451188f60bfd72'), ('bin/shader-replace/d5f6125b52723fc9.compute.views', 'fca72df707d143ab68051297672ab981236d9b47b4ecd957cb1e6ed585835d76'), ('bin/shader-replace/d72397c79be4bd1a.compute.dxil', 'edf05292e066fb1ab5b8074913ca3ada31521f9c93ee79f5eae3a8acdc37e0ef'), ('bin/shader-replace/dbdbf36298727135.compute.dxil', '6c1e23173693af2306e157c6d12ef724358b819f7f049e7359b3a0d7e0368e31'), ('bin/shader-replace/dbdbf36298727135.compute.interface', 'd2a68657eb4e9b034a15b8ee5a6249cd0091ae5d1397d9613e65cc39f8b919e8'), ('bin/shader-replace/dbdbf36298727135.compute.views', '8fc2be7d727c1305401f3636e2af3d63c8bbddba60f74ee2bd6022b780596d08'), ('bin/shader-replace/e4a9f58e3acfcf7b.compute.dxil', '2b083d14b468d2c4d7bc40d24ea756ed14ac9559cef5930ac44229433f648b6b'), ('bin/shader-replace/e8c962358d862e3f.compute.dxil', '18d3507dc7f19f2bf6cfae5e64e0aab7f1c3c55e368b2eb66f1b5938b3487c32'), ('bin/shader-replace/e8c962358d862e3f.compute.views', '35c0ff6f8ec48a7eb8fa82281441a835a5da5e3095049ff4802b1bd0411a3c0f'), ('bin/shader-replace/e9c39e7efe3c508d.compute.dxil', '9606773cc2608126048944efd8c40a340ab8a332a5b2eb9ac40c9b3a1766f4aa'), ('bin/shader-replace/e9c39e7efe3c508d.compute.views', 'c30c2ad58a1892e8745c9b3f8c02b47004a3c4ed7c2d766a2a948559c3a151b7'), ('bin/shader-replace/ecbdc68c0c21db6f.compute.dxil', '0a8850fa2d9f2cb115ecd0d82138f6872566dc97bb74de4791e6805113246005'), ('bin/shader-replace/f22a76fcb967ee59.compute.dxil', '7350f70b97d02e07f93dd505c2f142e1a665c6225df512b13626743dcaa4a8b7'), ('bin/shader-replace/f22a76fcb967ee59.compute.views', '1565712af5fdb73179514b98d63cd0c099867ed5b3f7ba0074bb244fef00bc7f'), ('bin/shader-replace/f607780aa8e502d0.compute.dxil', '86c89d1d0c8776043ff1297347569d2b7ca1fc7f6f7b688fc5db422039975821'), ('bin/shader-replace/f607780aa8e502d0.compute.views', '9ced871622a18c9f3ea08c9330a322e39c6338052072515118bb25d2cbbc5022'), ('bin/shader-replace/f656e96a62bb116b.compute.dxil', '2ff095ec944d5376ad09a6c41124a45d977f68d154177ad1509d0290f2483623'), ('bin/shader-replace/f656e96a62bb116b.compute.views', '4b3bd30493f945082e3d939a41cbc48df9bb8498baca0d91b9f010b3fbe33645'), ('bin/shader-replace/f76abe011ea678b3.compute.dxil', '245f06cd3e9cd173c0118633514b51d198e73c18743254b828a7e2fd71ef078d'), ('bin/shader-replace/f76abe011ea678b3.compute.views', '26b560e741df596114dc81cf5b8374f3226443172b716a143579ac6824868618'), ('bin/shader-replace/fb515ca95d694c18.compute.dxil', 'e4c0cbc115d0df36b58d1b429f4a77cd1ce262d82254d6dea847375ce92ed248'), ('bin/shader-replace/fb515ca95d694c18.compute.views', 'e25e31d21f0e1432138beb36c2fafd4605bbf469c2bfb2d85e0fae2eb1c5e25d'), ('bin/shader-replace/ffd9788ba9fec033.compute.dxil', 'a24fabab7abe1a3db2dc314dd5fce4ddde8912ba7710e11774f1a421720fde39'), ('bin/shader-replace/ffd9788ba9fec033.compute.views', 'c0ef0cc6c2cfc7f986b51f9eb8686889e66981e27eb6959a2fd0b0cc732f6488'), ('bin/shader-replace/heap-2097152/002e93a6cc2aa355.compute.dxil', 'e89f164e40d09b77ee6cdf50824d49572d236a3e7758c3628e4a7ef5b429b949'), ('bin/shader-replace/heap-2097152/02737aba304c298a.compute.dxil', '9a0d157928fcff822987764d10112c6ddb44df9f6b72114e3603a110a037a79d'), ('bin/shader-replace/heap-2097152/07c93bfb77fecebb.compute.dxil', 'fc7fd12708f603cc0ee112ed79fb161d0ddc4f8a81d5390e0334b875839cc9ab'), ('bin/shader-replace/heap-2097152/07fb4c723c4241ed.compute.dxil', 'afd19c172fd377ceccdbae3c499650e92b60fe7d44360f44d160aa2118293df8'), ('bin/shader-replace/heap-2097152/0873f80dd84a3c5c.compute.dxil', 'b7183648eb814be79e48f24e4bef5c391d546c41993bea011933055571f5a42e'), ('bin/shader-replace/heap-2097152/08e50a381bf0a55d.compute.dxil', '30931ebb1258a06e1ab09c2d631eef3091857ec843da575ba5c32ab04de95a44'), ('bin/shader-replace/heap-2097152/0e64f14fae060d04.compute.dxil', '31929896727c9173f54a2f3eac50bcc665b53c786f40aedeae94251eeb155934'), ('bin/shader-replace/heap-2097152/0f9382de73901605.compute.dxil', '5f27d0226f03c19233d617d46b35b9dac4c2880dd3676e0e5a00c1998450c1c0'), ('bin/shader-replace/heap-2097152/0fa0a1fcb90a8d21.compute.dxil', 'd42524d50de90d223d7dfda8f6b3aaf46b8c8fc9f9b2c17cef33ad6db267702e'), ('bin/shader-replace/heap-2097152/1250dc0656b3c091.compute.dxil', 'f4912136d0f7199bb7c26222f5ad1f9db0a176f0e31b80939abb7fb9b4367caa'), ('bin/shader-replace/heap-2097152/136986812880cead.compute.dxil', '61f754185a2f23a755f070fb9e4b9765cb0c95888d1c88333e461d1b1e573c16'), ('bin/shader-replace/heap-2097152/17829ac71aab4e8d.compute.dxil', 'b25e96cb944a920576b68981f0f2fafcace5d9b7ded2ab4fa66c04b514068aa0'), ('bin/shader-replace/heap-2097152/191ecaed66eea3b1.compute.dxil', '650cd4036b4f619f6da04aa835e37af2b23b10ec0a429f27d8e9d809787fbc8f'), ('bin/shader-replace/heap-2097152/1aa247ed3653b616.compute.dxil', '9a92a4f00117d02c29ff9de1e3b42bd7542e20990768b3ef195863f205a53f5d'), ('bin/shader-replace/heap-2097152/1f1fbd86759b3da2.compute.dxil', '09c4b59f1b3560b20829039a5c089dc606f1ad6ecaf764fbe47e9443bbb3f903'), ('bin/shader-replace/heap-2097152/221925bf9ed4e06e.compute.dxil', 'ef7fe616083b4e545a0b69b4ebdd0b35a67526572a31963adfe0b94290fbf8f7'), ('bin/shader-replace/heap-2097152/22f3f0f74693bff9.compute.dxil', '47df0394a06dde1a8e4e5902446bd5b53b10cf3fe23a5fb08853fe71e5c8af14'), ('bin/shader-replace/heap-2097152/2561af9577c47289.compute.dxil', '42f1d19472102cda902fd7c086158dde0cc37c493554667c48582bda20d0c054'), ('bin/shader-replace/heap-2097152/306e8053bb5c7b83.compute.dxil', '99ca4006955de27b1e23fb87639ba2e7f6597937455b8040985265c2100b156b'), ('bin/shader-replace/heap-2097152/32ed072b9f845048.compute.dxil', 'f0f93f142e11fd5b3e4e9f39e969c25b7f0650d45f6c40102e5edb905be04217'), ('bin/shader-replace/heap-2097152/3592426e3e9142d8.compute.dxil', 'c0027c49187b8bf2de5b12e3c1d639f66f4bc2d313c4f083fbb9886f247d7fdc'), ('bin/shader-replace/heap-2097152/36f04a4ed0ad1d9b.compute.dxil', 'cfc95fa43fb8266ec149e3290addb83763c92e74aa30e6b55a512579ee04ff55'), ('bin/shader-replace/heap-2097152/381ef16494cc782d.compute.dxil', '52b03d4b418c94391467a8555e28cac250ff4ec5168e20e342550296d2405d20'), ('bin/shader-replace/heap-2097152/3adb6fc86da11a5b.compute.dxil', '9786d7c35b130cfe343e12af1b545da8afbd2c4ea6378f2e70c4675c7f8fbde8'), ('bin/shader-replace/heap-2097152/3d121c93c7f9a057.compute.dxil', '5338e2fed12f9425afeadf5902e8b2f462e98c538bb246f9ff31ef55b7ef2be7'), ('bin/shader-replace/heap-2097152/41d9434155880e8a.compute.dxil', 'e7042969d56108262954765b0d01626b1275065d58317c62afae497cf76faf08'), ('bin/shader-replace/heap-2097152/43ce3255529b200a.compute.dxil', 'fa8983f9017fabd88269ff440cde6e0b377246e2ce7a3511345dee6080c350d9'), ('bin/shader-replace/heap-2097152/47c46db387f30d7e.compute.dxil', 'd8ac22d96a862e4a3525e69d112529e59c313a1e9756e1dd642d5c01f358a916'), ('bin/shader-replace/heap-2097152/4e816e1ef600ddcf.compute.dxil', '076a88c8c28291f80230d29ddc6e416d3fce640d364f88b5f337b531be6bc775'), ('bin/shader-replace/heap-2097152/51ada146938b49a2.compute.dxil', '1f6e53107e0b3de4bfa33a0313e60e308c0416d9709e88ae8cdde60e46c321d7'), ('bin/shader-replace/heap-2097152/534b3645dd344ab2.compute.dxil', '4b4da7f32bdb579629e67c1a859b181f201df31e60a1a812a9393d73ff0e0379'), ('bin/shader-replace/heap-2097152/559d9f0184e15fe3.compute.dxil', '7529c0940980f07503f4183356365a103686bdbd8f43a583682bbc18584af3ca'), ('bin/shader-replace/heap-2097152/5f13c9550dc4ab39.compute.dxil', '9642d301de535decf4d990db70d004d195a125f2973b88fc4e4cac2a9c66c3c7'), ('bin/shader-replace/heap-2097152/645f920002a6a43f.compute.dxil', '8d215bfed80b1b0dedec7cd2944abb491c9c8cd16f6f99dce27327acbf285dd1'), ('bin/shader-replace/heap-2097152/6871d6e4b3ac9a10.compute.dxil', 'f067be8d642dfda272ed062325946d7a0bee5155365ecf68906b4585fa3d44e1'), ('bin/shader-replace/heap-2097152/693d1d787d4a22eb.compute.dxil', '6c65ba1d0bb4f6f4c71443e463905022b0a68a25f54ee4fa8033210a49b7e66e'), ('bin/shader-replace/heap-2097152/6d7fe7745ab9c6d8.compute.dxil', '4ecad9c4a70639ef24ff0ab5c51e1cac81844f9b5c72e421d657982ee694e008'), ('bin/shader-replace/heap-2097152/7c1419b5888b6d38.compute.dxil', 'c04a6b9d80c31ddaabb544a4ef3ba233b846ef7a01eec99229b3d3cbecc99541'), ('bin/shader-replace/heap-2097152/7c649c422f6208e4.pixel.dxil', 'aab5f9c6e057667dcc72291e819e4d50bc461e50067d7d75616010186f8798f1'), ('bin/shader-replace/heap-2097152/7ec122fc9eedf367.compute.dxil', '508445ced3559e3be799e94dbadd98e24f33ea28fb857f2045cc30823ed41890'), ('bin/shader-replace/heap-2097152/813783478ebb80e6.compute.dxil', '09952ddba367794a5f004bf4118a33649a436ff929ab47353f9d83a21078932e'), ('bin/shader-replace/heap-2097152/881646f629ed5b13.compute.dxil', '05dee8bd9565e6db411b526bc4df03e89d9c2985e307ce231d59ef2290534e7a'), ('bin/shader-replace/heap-2097152/8e5d070d8d4793ea.compute.dxil', '178b1b25db3880ef92f922aac27378b2530d42179d4cb0666990f3cd5fa7b85d'), ('bin/shader-replace/heap-2097152/926c46bab3b86bd6.compute.dxil', 'e6d31be0f0c6f4f8852b8fa071a9fb0dbd98715485493ace09f1d779c4047e7e'), ('bin/shader-replace/heap-2097152/96ccb14ef981fd85.compute.dxil', '98c61744b32f0edff1b7e9939340027df5f7d93987e981511bbc66d0b07816b0'), ('bin/shader-replace/heap-2097152/9701445db7a7e2f9.compute.dxil', '968a0b2b285e4c08520138bb92fada6f4974e1a1e49f69c77d9f079879742eb5'), ('bin/shader-replace/heap-2097152/9ac4b1d124bf5473.compute.dxil', '53f19be021f69740275e7f36a56afea6f4422670232e1feb6d237398bc2e79ba'), ('bin/shader-replace/heap-2097152/9ad3577822ed8af2.compute.dxil', 'cb58d72c740cf015302e99145502aa41a5a9e81d8e8392b731b283bcddae1d03'), ('bin/shader-replace/heap-2097152/a10179ab7eda0dc3.compute.dxil', 'c7d2beca3fdc6b5fb3cdb3810a4d5f5a9904334e703fbe032bcda627fd7a8ee1'), ('bin/shader-replace/heap-2097152/a1b20bc47e3c9597.compute.dxil', 'edc243e60fcb12538037a81a6e7e77bb804104f583882465c36ab87ba64e56b4'), ('bin/shader-replace/heap-2097152/a1bf269d5b19f025.compute.dxil', '0b0ceb2ba42ba2003cb5d4af0c78ee4b14ba517e1f9de718488fe4ae4d76e29e'), ('bin/shader-replace/heap-2097152/a41f0b553a07e79d.compute.dxil', 'b1131d067dfa16a3ab3606518e05af8f95d25c03abdab479c29097bddad360be'), ('bin/shader-replace/heap-2097152/a74a0746279f960d.compute.dxil', '028e69783f84c84d1aea4f8bcc9f57cbacc3076d29a7720a9db299b6246c32aa'), ('bin/shader-replace/heap-2097152/a96bb7e19625fc8d.compute.dxil', '36e6a455654d762407a8a76ce05c5debc0db6310cdfedd8c9b3f9c4c3171571d'), ('bin/shader-replace/heap-2097152/aeb93e0888250bd3.compute.dxil', '60df2a6184b2234b6d6a223aacf4bbdd8017714ebc3335f46e43a2de39aa1029'), ('bin/shader-replace/heap-2097152/afeea48bbb9913ad.compute.dxil', '0f07a270b88510f881e2ad4f663e980c1c8a211dfc701bc90130fcadce8f4189'), ('bin/shader-replace/heap-2097152/b0f711280e298008.compute.dxil', '722e875d6fb7b6a578ac19d6b21b207fdcf27b3194d7603b28c7a9b54ce0d180'), ('bin/shader-replace/heap-2097152/b1e1f8b58b12a8bb.compute.dxil', '6cfe403cdfc470dd527ac9a965e9189221a1aa77110b4809809d8fd83d6d9214'), ('bin/shader-replace/heap-2097152/b1eb5db361c10621.compute.dxil', 'd78b82f5a8bf1de6b338c1772f4212da1c0b8abdbf572ae09b306116e96c6f43'), ('bin/shader-replace/heap-2097152/b58eb3ca6ee46427.compute.dxil', 'b25f8438a879b2779c728f66c24c859c7c33754738626264c97214dab9816563'), ('bin/shader-replace/heap-2097152/b8f3f7979d6bbc50.compute.dxil', '28c2cce78829cfb3bc112e7d0a9187837c4cbba16d9a0a06d688036656a6fab7'), ('bin/shader-replace/heap-2097152/b96880482a17f632.compute.dxil', '0106c153a33aff3cf430b5114a9b67281024e15831b8d1b75c7b50df5feecbc6'), ('bin/shader-replace/heap-2097152/be1e7049f0bd75d0.compute.dxil', 'eabda248f4f594cfd739c9dcd6bae89a90bcb65f3bb11c3a389c438a167389c5'), ('bin/shader-replace/heap-2097152/be59cd593738e557.compute.dxil', '0c8fd431bcdd8c36aec5135274d1928f5206238babaefd3d15950e46b6ae2b16'), ('bin/shader-replace/heap-2097152/c07823591d4c66c0.compute.dxil', 'cbdf4261d427c763ef6cf82abca2ec28f43bec9ba8352194e756f7db2c88de91'), ('bin/shader-replace/heap-2097152/c2d3fdeffa839418.compute.dxil', '3ab7d3c6fea3d2c9fc4ad5db69ec98984e517ef0f9d801071507ca9f0b35ed95'), ('bin/shader-replace/heap-2097152/c3f65a5eb6b8cbb3.pixel.dxil', '0e79b5585da0a69dd321153181484b07c7507bb2c2813f4f2fdde95535d8742d'), ('bin/shader-replace/heap-2097152/c4183d3cbee28e8e.compute.dxil', '9d1f2fa14ae67e62100ce75e0f74b3c20597a7cb975267c0b72d224b226fa002'), ('bin/shader-replace/heap-2097152/c44697c4f620d86e.compute.dxil', 'eabda248f4f594cfd739c9dcd6bae89a90bcb65f3bb11c3a389c438a167389c5'), ('bin/shader-replace/heap-2097152/ca91c1392fd098a4.compute.dxil', '0ad77acc565233c06b24fe578efbf44f2a6a4a861f42a2f792016d7672440a92'), ('bin/shader-replace/heap-2097152/caf96a3229145fa6.compute.dxil', 'db4956dc87460b9861cd07b6f0d6a836d40a8e682e92be1cb4b5a6a1df8d15c5'), ('bin/shader-replace/heap-2097152/d3c330847c597f3c.compute.dxil', '1ce4854dbab8f058e90fa8df8216c7b692f8e3cc1800d712acf04924c140e52a'), ('bin/shader-replace/heap-2097152/d50c03da6d935d87.compute.dxil', '13612479224a76901948daa143ea7aa0a8dd0d75e37d35c8b5ffbaf0c8663bcc'), ('bin/shader-replace/heap-2097152/d5f6125b52723fc9.compute.dxil', '0ad77acc565233c06b24fe578efbf44f2a6a4a861f42a2f792016d7672440a92'), ('bin/shader-replace/heap-2097152/d72397c79be4bd1a.compute.dxil', '3add24311f629bdca8e6513bf4da49ce3d983ce1a602318918483a78e487381a'), ('bin/shader-replace/heap-2097152/dbdbf36298727135.compute.dxil', '072bc0b860caf968f352d57e021ede4d38923b3d3db27c3b938027c82eda6731'), ('bin/shader-replace/heap-2097152/e4a9f58e3acfcf7b.compute.dxil', 'cd2bf87482f37bacce9952777b0576fc18218e8c6ddc85506e4c2a86c96fffc8'), ('bin/shader-replace/heap-2097152/e8c962358d862e3f.compute.dxil', '5414bd2cde5665a2357b4a1ef2df1c5686a4b7030380111aeed55e1e874aa6fc'), ('bin/shader-replace/heap-2097152/e9c39e7efe3c508d.compute.dxil', '6a6fef87e068265bb91e018120cb871c4605f2d0782e4f161499cb7aef6d6ef8'), ('bin/shader-replace/heap-2097152/ecbdc68c0c21db6f.compute.dxil', '1be90768ae675b4e499b49b181dda168fb93ba6a91f06bb5da55c1a4ebf737f7'), ('bin/shader-replace/heap-2097152/f22a76fcb967ee59.compute.dxil', '824b860efa0d3a798e8fd23e24189d6533810d604fbac20e2d68558f3d11594c'), ('bin/shader-replace/heap-2097152/f607780aa8e502d0.compute.dxil', 'f9ec9ce63a9e724a18f936bed10cd006706abb6c5d8963a16e43436b0c46dc90'), ('bin/shader-replace/heap-2097152/f656e96a62bb116b.compute.dxil', 'a125a8fca7b445a9a1e3c8298c4d58df37cb946a1276e8e3e0427de20e67e7f6'), ('bin/shader-replace/heap-2097152/f76abe011ea678b3.compute.dxil', '5f27d0226f03c19233d617d46b35b9dac4c2880dd3676e0e5a00c1998450c1c0'), ('bin/shader-replace/heap-2097152/fb515ca95d694c18.compute.dxil', '531e5f4b80c72d19fcb5be7578d8123035a43181423ff348c77ac22b3d8b87cd'), ('bin/shader-replace/heap-2097152/ffd9788ba9fec033.compute.dxil', '79c3f6acad737da37112fde91c9fdba4163636c9dde96f7d9f13c1ac77ab8008'), ('bin/shader-replace/nvidia-od/191ecaed66eea3b1.compute.dxil', '872a4ab22ce0bf38a42fa9918003ba2f5c50282ed4cb8379e471f4e1a26077ad'), ('bin/shader-replace/nvidia-od/heap-2097152/191ecaed66eea3b1.compute.dxil', '98d77a2376cbd4266f95d2cadcb2dc37255992bae8dd1d1cebdbfd5b6be8b4d7')]

def require_companions(entries):
    for relative, expected in entries:
        parts = relative.split("/")
        if not parts or any(not p or p in (".","..") or ":" in p or "\\" in p for p in parts):
            raise ValueError("官方包内路径异常，未更新。")
        target = ROOT
        for p in parts:
            target = target / p
            if not target.exists():
                raise ValueError(f"该发布需要配套文件 {relative}；请使用同版官方更新包。")
            plain(target)
        if not target.is_file() or digest(target) != expected:
            raise ValueError(f"配套文件 {relative} 已变化；请使用同版官方更新包。")

def connect(url, *, binary=False):
    if not (url.startswith(API) or url.startswith(RELEASE)):
        raise ValueError("不是 LARP 官方发布源。")
    req = urllib.request.Request(url, headers={"User-Agent": "LarpPortableToolbox/1.2",
                      "Accept": "application/octet-stream" if binary else "application/vnd.github+json"})
    response = urllib.request.urlopen(req, timeout=12)
    landing = urlsplit(response.geturl())
    allowed = ("github.com","release-assets.githubusercontent.com","objects.githubusercontent.com",
               "github-releases.githubusercontent.com") if binary else ("api.github.com",)
    if landing.scheme != "https" or landing.hostname not in allowed:
        response.close()
        raise ValueError("官方发布链接跳转异常。")
    return response


OFFICIAL_TAG = re.compile(r"v\d+\.\d+\.\d+(?:-rc\.\d+)?", re.ASCII)
RELEASE_INDEX = API + "?per_page=50"
class NotMatchingBuild(ValueError):
    pass

def get_index():
    with connect(RELEASE_INDEX) as r:
        body = r.read(3 * 1024**2 + 1)
    if len(body) > 3 * 1024**2:
        raise ValueError("官方发布清单超出大小上限，当前 EXE 未替换。")
    result = json.loads(body)
    if not isinstance(result,list):
        raise ValueError("没能读取官方发布清单，当前 EXE 未替换。")
    return result

def official_entries(obj):
    tag = obj.get("tag_name","")
    if obj.get("draft") or not OFFICIAL_TAG.fullmatch(tag):
        return
    available = {
        f"larp-{tag}-{platform}-{kind}.zip":kind
        for platform in ("windows","windows-nvidia") for kind in ("UPDATE","FULL")
    }
    for a in obj.get("assets",[]):
        name = a.get("name","")
        if name not in available:
            continue
        url = RELEASE+tag+"/"+name
        size = a.get("size")
        checksum = a.get("digest") or ""
        if not checksum:
            for line in (obj.get("body") or "").splitlines():
                if re.search(r"(?<![\w.-])"+re.escape(name)+r"(?![\w.-])",line):
                    match=re.search(r"(?<![\da-fA-F])[0-9a-fA-F]{64}(?![\da-fA-F])",line)
                    if match:
                        checksum="sha256:"+match.group()
                        break
        if (a.get("browser_download_url")==url and type(size) is int and 0<size<=ZIP_LIMIT
                and re.fullmatch(r"sha256:[0-9a-fA-F]{64}",checksum)):
            yield obj, name, available[name], url, size, checksum[7:].lower()

def locate_local_archive(candidate, name, size, checksum):
    for d in candidate.parents[:4]:
        f=d/name
        if f.is_file() and not f.is_symlink() and f.stat().st_size==size and digest(f)==checksum:
            return f
    return None

def examine_release(archive, wanted):
    with zipfile.ZipFile(archive) as z:
        candidates=[i for i in z.infolist() if i.filename.split("/")[-2:]==["bin","larp.exe"]]
        if len(candidates)!=1 or not 256<=candidates[0].file_size<=LIMIT:
            raise ValueError("官方包中未找到唯一的 LARP EXE。")
        exe=candidates[0]
        with z.open(exe) as f:
            if hashlib.file_digest(f,"sha256").hexdigest()!=wanted:
                raise NotMatchingBuild
        prefix=exe.filename[:-len("larp.exe")]
        companions=[]
        seen=set()
        for i in z.infolist():
            if i.is_dir() or i==exe or not i.filename.startswith(prefix):
                continue
            relative = "bin/"+i.filename[len(prefix):]
            if relative.casefold() in seen:
                raise ValueError("官方包内存在重名文件，未更新。")
            seen.add(relative.casefold())
            if Path(i.filename).suffix.casefold() in (".cmd",".bat",".ps1"):
                continue
            if i.file_size>ZIP_LIMIT:
                raise ValueError("官方更新包的配套文件过大，需用整包。")
            with z.open(i) as f:
                companions.append((relative,hashlib.file_digest(f,"sha256").hexdigest()))
        require_companions(companions)

def declared_exe_hash(body):
    for line in (body or "").splitlines():
        if re.search(r"larp\.exe.{0,12}sha[- ]?256",line,re.I):
            m=re.search(r"(?<![\da-fA-F])[0-9a-fA-F]{64}(?![\da-fA-F])",line)
            if m:
                return m.group().lower()
    return None

def embedded_version(candidate):
    with candidate.open("rb") as f, mmap.mmap(f.fileno(),0,access=mmap.ACCESS_READ) as m:
        found = re.search(rb"(?:LarpCity[ \t]+|larp build[ \t]+)(v[0-9]+\.[0-9]+\.[0-9]+(?:-rc\.[0-9]+)?)",m)
        return found.group(1).decode() if found else None

def official_package(candidate, wanted):
    index=get_index()
    hint=embedded_version(candidate)
    entries=[e for obj in index for e in official_entries(obj)]
    local=[]; remote={}
    for e in entries:
        obj,name,kind,url,size,checksum=e
        declared=declared_exe_hash(obj.get("body"))
        if declared and declared!=wanted:
            continue
        path=locate_local_archive(candidate,name,size,checksum)
        if path:
            local.append((e,path))
        if kind=="UPDATE" and obj["tag_name"] not in remote:
            remote[obj["tag_name"]]=(0 if declared==wanted else 1 if hint==obj["tag_name"] else 2,e)
    order=sorted(remote.values(),key=lambda pair:pair[0])
    zipped=local+[(e,None) for _,e in order[:3]]
    if not zipped:
        raise ValueError("官方清单里没有可核验的配套发布包，当前 EXE 未替换。")
    errors=[]; tried=set()
    for e,local_path in zipped:
        obj,name,_,url,size,checkout=e
        tag=obj["tag_name"]
        if name in tried:
            continue
        tried.add(name)
        try:
            with tempfile.TemporaryDirectory(prefix="larp-release-verify-") as tmp:
                cached=Path(tmp)/name
                if local_path:
                    shutil.copyfile(local_path,cached)
                else:
                    print(f"核对 {tag} 官方包中的 EXE，不运行候选文件。",flush=True)
                    with connect(url,binary=True) as f,cached.open("xb") as out:
                        left=size
                        while left:
                            chunk=f.read(min(left,1024*1024))
                            if not chunk:
                                break
                            out.write(chunk)
                            left-=len(chunk)
                        if left or f.read(1):
                            raise ValueError(f"{tag} 官方包长度异常。")
                if digest(cached)!=checkout:
                    raise ValueError(f"{tag} 官方包未通过完整性校验。")
                try:
                    examine_release(cached,wanted)
                except NotMatchingBuild:
                    continue
            commit=obj.get("target_commitish")
            if not isinstance(commit,str) or not re.fullmatch(r"[0-9a-fA-F]{7,40}",commit):
                commit=tag
            channel="Windows NVIDIA 上游预发布版" if obj.get("prerelease") else "Windows NVIDIA 上游发布版"
            print(f"已识别：{tag}（{channel}）。",flush=True)
            return tag,channel,commit
        except (OSError,TimeoutError) as exc:
            errors.append(tag)
    if errors:
        raise ValueError("部分官方包暂时连不上，未能确认来源，当前 EXE 未替换。可把同版官方 ZIP 和解压的 EXE 放在一起再拖。")
    raise ValueError("未找到匹配的 L 组 Windows NVIDIA 官方发布记录。改名无效；若是较早的原版，请把同版官方 ZIP 和解压的 EXE 放在一起再拖。当前 EXE 未替换。")


RC126 = "62d78fe11dd3ae0d8da685df95b7f5a0fdc28ba5f061db7185bb47f948fa77ac"
# Verified against the official FULL archive 571068e498059335a4178886591e5252d9274ae6e8486bb32d8a3e9281cb84cc.
RC126_COMPANIONS = [
    ('bin/D3D12/D3D12Core.dll', '70a6d47d335b4a15180544c01a35b84474522a369dc582d85fe057313a3aeaa0'),
    ('bin/D3D12/d3d12SDKLayers.dll', '3140822f550003d322b0a0681e0c40af7364c561296a1d7eeb96b3258c9cd32d'),
    ('bin/dlss/nvngx_dlss.dll', 'd00b5b0ab29c3ca101b70c3a5ecb3a01b7ef33766a3383a28a18623083e6123e'),
    ('bin/dlss/nvngx_dlssd.dll', 'b49435ae346f227feafe7bbe937d88277ea0ee7323975ec06488f377fdb46cee'),
    ('bin/dlss/nvngx_dlssg.dll', '8d59d49b36410dd6b62fef2503a5871d347415bd85d943fa0848563a95dd50c7'),
    ('bin/fsr/amd_fidelityfx_framegeneration_dx12.dll', 'e6843252f58b0341a0d80f6a20bc0d840643ee95bc48c22cac08745344577bb6'),
    ('bin/fsr/amd_fidelityfx_loader_dx12.dll', 'e2191d3c0828be45eb8affd4e3ec0378f2293adc345b772a7170edcf3b021ecb'),
    ('bin/fsr/amd_fidelityfx_upscaler_dx12.dll', 'aad4fccccb29084a655f9a4f9f613bd22c8c03fb4a0f8840148cc6543b4ccace'),
    ('bin/msvcp140.dll', 'def46aa6a8f72f27bafac0c43334419486a4d1dcdb6c479a8ef7034b3e1fa4cb'),
    ('bin/shader-replace/002e93a6cc2aa355.compute.dxil', '3607d118f1ec7dbca01d3253e265871f09650cb93a8d7aa58032a3d94e1d6e13'),
    ('bin/shader-replace/002e93a6cc2aa355.compute.interface', '1d48092f7ddacfac7162f30d7f12e4801a52840c5072d732af0931e748c80908'),
    ('bin/shader-replace/002e93a6cc2aa355.compute.views', '7126f85a9f064e7dccc50e3bb2ebbce23331ecee544da7cb6b2c5ff1f0e739bb'),
    ('bin/shader-replace/02737aba304c298a.compute.dxil', '55df5177b7287b24f78c6d52779c64f86e9a5af8afc131bcc6bef3568c3a71d0'),
    ('bin/shader-replace/02737aba304c298a.compute.views', '877c95c95cdf63b96a6f7a9369f70e439598fe886a46930c163bd4e344c05c1c'),
    ('bin/shader-replace/07c93bfb77fecebb.compute.dxil', '0b6c5ca7eba9a46e7e7125f22d50e9d0c33c5f1f8e3508e1172bdb624444c536'),
    ('bin/shader-replace/07c93bfb77fecebb.compute.interface', 'f075e8bae00fd0f80d636bb15bf5c68c0ea430870de2efdfc5ce2fcf6fff67c3'),
    ('bin/shader-replace/07c93bfb77fecebb.compute.views', '73129455323847d38a3d3d6e7b79b5e841417beaf42933924bacb4298f336391'),
    ('bin/shader-replace/07fb4c723c4241ed.compute.dxil', '8ae63951d61f2ad73d8bbc4846c423971399adc78be270a053d4c192c9bd32f7'),
    ('bin/shader-replace/0873f80dd84a3c5c.compute.dxil', 'ff9217f80f3a8e83963dfe97405b28dd0fca5fb259f1c2b2a9747a40251ef995'),
    ('bin/shader-replace/0873f80dd84a3c5c.compute.views', '3d6eeba8a1ab25a37a93877f12d2abe8bf2e5465a24ad2bb7d787597a8197656'),
    ('bin/shader-replace/08e50a381bf0a55d.compute.dxil', 'c8ddd30714d2affa6bc2e647865cbb2afa3d39b2d3fd28bc3f4fb5ad020a9c50'),
    ('bin/shader-replace/08e50a381bf0a55d.compute.views', 'bffc79f1ff487e6dc688aed8c5eec8148b18389bd6a3385b14e075730956fb8a'),
    ('bin/shader-replace/0e64f14fae060d04.compute.dxil', '471ab9cf66f1e6853e7a06eaaa23ac45d9875efd18bffe59753172adf7af9359'),
    ('bin/shader-replace/0e64f14fae060d04.compute.interface', '6c1730e02e084751a8e948605ee01fc74906234b8651b189ded108857b2e9f09'),
    ('bin/shader-replace/0e64f14fae060d04.compute.views', '5312edea3305fcc21165bee3dec7f9f8ace21897573f022766e16e78ec945c15'),
    ('bin/shader-replace/0f9382de73901605.compute.dxil', '245f06cd3e9cd173c0118633514b51d198e73c18743254b828a7e2fd71ef078d'),
    ('bin/shader-replace/0f9382de73901605.compute.views', 'fc87b032423b103b21b45605e9016f95818075f9f88d8a8988c86debd7abd273'),
    ('bin/shader-replace/0fa0a1fcb90a8d21.compute.dxil', '33ee54744592e2e25406713011336b19707826abb1d9b9368790a784aef71b74'),
    ('bin/shader-replace/0fa0a1fcb90a8d21.compute.views', 'b53ca1d46d93935af99bc2546eb26e808c3d7d531e00f7fda4f7da682762cdfb'),
    ('bin/shader-replace/1250dc0656b3c091.compute.dxil', '09c6bece9fc8964562ddc60e0bc5dd5f40668d69a0c964bcae8611fd97a9e692'),
    ('bin/shader-replace/1250dc0656b3c091.compute.views', '2f3cfc3457fca89e447a4d5699b0f5c7e7948cc7f3088dea93697047c05056fd'),
    ('bin/shader-replace/136986812880cead.compute.dxil', 'c65809a18dc9f207d1a736ee97da43c02323ee42a5159625dcbf0954b3a33a8a'),
    ('bin/shader-replace/17829ac71aab4e8d.compute.dxil', 'd6c7e7e9eb4b42d3c0fc54535b06c6858da0fbf09bf092bd3d59793c3c89b854'),
    ('bin/shader-replace/17829ac71aab4e8d.compute.views', '7bb487730bb950575d38746ffb8f4e572831a30d0ed40f514c53f6cac51c47b3'),
    ('bin/shader-replace/191ecaed66eea3b1.compute.dxil', '90d431074ef50c8092ba02fce3b744311720097c9e6c5151388a17e8147c7618'),
    ('bin/shader-replace/1aa247ed3653b616.compute.dxil', '390ffec10220d516bfd2aa332ad335ef0f5f6582a26103cc7ea283abb41088c7'),
    ('bin/shader-replace/1f1fbd86759b3da2.compute.dxil', '07cd9893a35443cd248bd736e6185b9f806dd7bc7b1cdf91b6255e3fb276dcdd'),
    ('bin/shader-replace/221925bf9ed4e06e.compute.dxil', 'b206e232646a3bae2d6d68ae56d5896455e24d210504d87f9ce78779164ae191'),
    ('bin/shader-replace/221925bf9ed4e06e.compute.views', '2a0ecaa86cd4df8c4137b1324b4a79e250f4e1b2e5676fff6e16de41ccbbac05'),
    ('bin/shader-replace/22f3f0f74693bff9.compute.dxil', 'cbf87b8056650ec568b2bf112c1c50678d9d8bdfc16823ee108492ce5d276493'),
    ('bin/shader-replace/22f3f0f74693bff9.compute.views', 'e45bc155913b06ad959604772748922894ed611a430f1bec46feeef4ca81eccf'),
    ('bin/shader-replace/2561af9577c47289.compute.dxil', 'e23b8ceb1be7337e717ebf50f3f2eb07f9244efb3b44743f1d5f82c56124b25d'),
    ('bin/shader-replace/306e8053bb5c7b83.compute.dxil', '3d32291bd41dc1ea0b21fe9a942aa160ef3c37c2b64000549aa2c577e8ae66cc'),
    ('bin/shader-replace/306e8053bb5c7b83.compute.views', 'f3ad218639a6aad1a8110a4f27006ce13f083bad981818e0b0377a8d49ab2b23'),
    ('bin/shader-replace/32ed072b9f845048.compute.dxil', 'c719c2b7c52e80d8f340e22bf307481313489c650272b9648174213fbc392623'),
    ('bin/shader-replace/32ed072b9f845048.compute.views', 'd913c2d182243a86697638bccffd4e40758be4360444768a9152bdd06361fd06'),
    ('bin/shader-replace/3592426e3e9142d8.compute.dxil', '455309228016c35c9101bc9e682d1d818a4fdbe5e0fc9a34295f7a72a9cdda8d'),
    ('bin/shader-replace/3592426e3e9142d8.compute.views', 'ef51106a7e4d434224cbc6ca94d441c1a76a22c0bbd2acdf470e68788b80bc46'),
    ('bin/shader-replace/36f04a4ed0ad1d9b.compute.dxil', '06fe2e072bf3cfffea1b5dc6fbe58f18d4649363571ec1df9f1dd73756f29f75'),
    ('bin/shader-replace/36f04a4ed0ad1d9b.compute.views', '7d23429092f44a34548ea7896c60b10db63a38acf41884b1f19c1b79c105e2cf'),
    ('bin/shader-replace/381ef16494cc782d.compute.dxil', '2aa3610ef5f01508c7b57f602e6721bc9207baeb650f4ba7062437cf77d9c4ef'),
    ('bin/shader-replace/381ef16494cc782d.compute.views', 'e0587003be55432308f06ff4043d1c93174446c5938a08c7932a9a1da9b3e260'),
    ('bin/shader-replace/3adb6fc86da11a5b.compute.dxil', '58730bd9133b1bbb3c2ccbdba1cf6b7f7e676451b61d008808249aad572b4a00'),
    ('bin/shader-replace/3adb6fc86da11a5b.compute.views', '38ea977e8549d83e71b7aabacd7689a621fb180e33ca112d311fd536112090b3'),
    ('bin/shader-replace/3d121c93c7f9a057.compute.dxil', '6486417d159ee8fe2df29dcfd928c9462a9abc3e5652ced67346e68e653cfb17'),
    ('bin/shader-replace/3d121c93c7f9a057.compute.views', '39b1371c4493b018e14ecbbd2ff75e078da5656bcf1cf88e771899b534ea5d15'),
    ('bin/shader-replace/41d9434155880e8a.compute.dxil', '0ef94978125df69f21a802aaee11abc3ee2751d071c8d38f92baf7c8a70d32a7'),
    ('bin/shader-replace/41d9434155880e8a.compute.views', 'c759c0fa0ba6fc056f8573176b3271844c9d38b0799d40627e921e394a871bda'),
    ('bin/shader-replace/43ce3255529b200a.compute.dxil', 'e204bbceb1154e506ed39e334cf31b02415cdde3e6d8fffc1d5c59e132cdb13f'),
    ('bin/shader-replace/43ce3255529b200a.compute.views', 'e16d4b6d9b6f933e4adc3e728f59c208b6e1a345410972dd846021292d2ca3c5'),
    ('bin/shader-replace/47c46db387f30d7e.compute.dxil', 'e28e6b6169e2e85414b4eb10ef91dde3a0710e4cdae9e6f9da2164a749942de2'),
    ('bin/shader-replace/47c46db387f30d7e.compute.views', '8a89cb407d20fccec866b7b1df8ff997a4498619b8cf363cdcfa4e2e435b7c09'),
    ('bin/shader-replace/4e816e1ef600ddcf.compute.dxil', 'cc97e463576fbe09a1e47a5b781d1917d6cc6fb597c89231e9acc285b7072ce6'),
    ('bin/shader-replace/4e816e1ef600ddcf.compute.views', '6395f1a1c9fdeb8ee5bb9c76e8d90a10f74b9d63c0360a5978ed3a53b11d8c28'),
    ('bin/shader-replace/51ada146938b49a2.compute.dxil', '8def4dcc1421470cc064c67917b4beb84ee9fe94b2e8e41e70d68e8fc37dc278'),
    ('bin/shader-replace/51ada146938b49a2.compute.views', '3d6eeba8a1ab25a37a93877f12d2abe8bf2e5465a24ad2bb7d787597a8197656'),
    ('bin/shader-replace/534b3645dd344ab2.compute.dxil', '7543b79118175c5de3eb714a8b8961dd5ec4ba74bab5b15b1615807c6dffcdfe'),
    ('bin/shader-replace/534b3645dd344ab2.compute.views', 'd3d8acbaff7af277f5d0b1bae6ae85a88b1fa298cee556bc839ee96e7387ccc3'),
    ('bin/shader-replace/559d9f0184e15fe3.compute.dxil', 'd3d3f7f2f7fcc10c2b9e54a130c24ffbb4f07153f9531cf86aea8dc880cc80f4'),
    ('bin/shader-replace/559d9f0184e15fe3.compute.views', 'db10a48d6a086b51257543c7d3d2da86e28c138125ab7ceb1859ca92b31fb7b6'),
    ('bin/shader-replace/5f13c9550dc4ab39.compute.dxil', '4541f55c5ff6d55f53e980c4e4c333eb46e1ca7a9270592526fb55e2fe70ed28'),
    ('bin/shader-replace/5f13c9550dc4ab39.compute.views', 'f1903fdc38e9a6facfbe02204bc8f6924651508acbf4b20beeb786a6a24b726e'),
    ('bin/shader-replace/645f920002a6a43f.compute.dxil', 'b8330d96ebd02f4db48f23c7fb91d496b8bed834c3e0f747fada7ea87e85f847'),
    ('bin/shader-replace/645f920002a6a43f.compute.views', '1f85d50d059838331326db437973151d08f2c38c06f85f00938ef58c51c0970d'),
    ('bin/shader-replace/6871d6e4b3ac9a10.compute.dxil', '28fbe937ffe9a1255f38879bdb0d5c1b95c0e57c2b9ada7afdb9860f5f2b300b'),
    ('bin/shader-replace/693d1d787d4a22eb.compute.dxil', '0bce52606e8c94c54cb588022e1d28e02e51b0a2d5565e7cbe824bf252260397'),
    ('bin/shader-replace/693d1d787d4a22eb.compute.views', '682e4e34d150c0028d266860a2f601e2c487b8598e93676371ccc8ec6546fd96'),
    ('bin/shader-replace/6d7fe7745ab9c6d8.compute.dxil', '3e7d5b6aca04d6c3cc9e782e933e095b3f27856a54a1ace979e09cffc5ee2a48'),
    ('bin/shader-replace/6d7fe7745ab9c6d8.compute.views', 'ac1d543e36c1e554482959087b2e367f8136394d2b7c2c1e0b35d5b323d24ad7'),
    ('bin/shader-replace/7c1419b5888b6d38.compute.dxil', 'c0d5cf7eb3808ba6cda2b64f5481c95a707ed3c3fdfe6252c50737e9d066a7eb'),
    ('bin/shader-replace/7c649c422f6208e4.pixel.dxil', '179908c57c02092b15cdf4ba18e6cece23ad80445f627b38c6e5744e3be0a866'),
    ('bin/shader-replace/7ec122fc9eedf367.compute.dxil', 'a3a8c78593d793cb73be91f7343716ef8d37c4acc3c76dffef607fc6dcd99ed5'),
    ('bin/shader-replace/7ec122fc9eedf367.compute.views', '57617723f910e011eba98652829bc17e23253fce4e69a800bcd22895841fc27b'),
    ('bin/shader-replace/813783478ebb80e6.compute.dxil', '0b4682945ccb665ccf62921681039ccf38a59bf30a4cb5f80a43549ef4547c14'),
    ('bin/shader-replace/813783478ebb80e6.compute.views', 'd81c1849900a9777cb9f8caebf042117d74818e1e19153d63e834d98acc1ca68'),
    ('bin/shader-replace/881646f629ed5b13.compute.dxil', 'b126670f616848b4a90512976f66471f076929f81adce4a709ba97014f5bea03'),
    ('bin/shader-replace/881646f629ed5b13.compute.views', '5427b56c951ebe9845073ddd634de502a206257fed4aefb63c590e8769adab5b'),
    ('bin/shader-replace/8e5d070d8d4793ea.compute.dxil', 'c7b3512575495ff6f292166734aa94ec32fee6633c6e2aaef6ece7667e1a06cb'),
    ('bin/shader-replace/8e5d070d8d4793ea.compute.views', 'e015b0b586be0d04af7dc5b7ca47a604dda085d17eebb0e0d463b54efbbc4a77'),
    ('bin/shader-replace/926c46bab3b86bd6.compute.dxil', 'eeaafcc5fe45bf3b918fcaab3e3d0345702c178fa9ec69b949f2c732b98ce55b'),
    ('bin/shader-replace/96ccb14ef981fd85.compute.dxil', '45b14a0f9bb1749fedb2226b18afbefabe55d3766c98d993f94bd09e6e8f45b1'),
    ('bin/shader-replace/96ccb14ef981fd85.compute.interface', '9149dad9066035885aa97213f3d0e42ce5d48ee798a0b89686e8ae928f9842b6'),
    ('bin/shader-replace/96ccb14ef981fd85.compute.views', '02ce8ca6372d63d428ff9e2c26f447514c62137041c8e04a74a7b89f24681280'),
    ('bin/shader-replace/9701445db7a7e2f9.compute.dxil', '8813719017ee85bc72678144520b94a73d4d9d899e241702a96c0f8b18498fbf'),
    ('bin/shader-replace/9701445db7a7e2f9.compute.views', '9294c3485e21560c4508dea3087131c787e67404b244c06a5b22f47a2e2c266e'),
    ('bin/shader-replace/9ac4b1d124bf5473.compute.dxil', 'b243b6103925c226aa09e83946b0a7d5ea230dc51b28acf11709f0d3f918d62b'),
    ('bin/shader-replace/9ac4b1d124bf5473.compute.views', 'a1d61aee22cdf8252290c2ff1b55ef5fa7d313065f90048641194412848888f3'),
    ('bin/shader-replace/9ad3577822ed8af2.compute.dxil', '1585260e9e793e02d6b29d75c17c0546d81a45f5f5fdb82ec9e98cdcfef33782'),
    ('bin/shader-replace/9ad3577822ed8af2.compute.views', 'a5b50ae1e3c75ac7b9b39d26b3af426399300f4b3cb539b5d2d0cfc5dda9de51'),
    ('bin/shader-replace/a10179ab7eda0dc3.compute.dxil', 'fc6f16139518ab1e2805c687b62091341d1b3d895373797efd0640697872fd09'),
    ('bin/shader-replace/a1b20bc47e3c9597.compute.dxil', '91467bd956487dd291da568f408016cf8ce2eb9898902e174c1176e388ef6e8e'),
    ('bin/shader-replace/a1b20bc47e3c9597.compute.views', 'da9e937f22ae0d36e37f3c0269be7a1b117fc06308eb9a8ca7c96c852d722842'),
    ('bin/shader-replace/a1bf269d5b19f025.compute.dxil', '27a395fe3ddcc7129e8ae51d14346f27636036ddba2c831e1a11e196d44423d5'),
    ('bin/shader-replace/a41f0b553a07e79d.compute.dxil', '0b0b34130a9efdc5d92d71e3acf60985fc3c4e5ebfff50ae1e0268642eda2c78'),
    ('bin/shader-replace/a41f0b553a07e79d.compute.views', 'b89462b632de3dfdbd2ce1eaf51ec9c988575c5ef64745a1d6b38cfdbbcecb87'),
    ('bin/shader-replace/a74a0746279f960d.compute.dxil', 'c01a6581ac1bb8aeb242d5f60445540a5163bcd39c928f2920be71ca854d919c'),
    ('bin/shader-replace/a74a0746279f960d.compute.views', 'bcb0bcdc4b73fb4cfd9268c1a4de907394b922de990cf7bafa27958d8b8115fb'),
    ('bin/shader-replace/a96bb7e19625fc8d.compute.dxil', '091d111db742932ad7d01dced5a832669adc3092dc3082f2ad6a40a04ecc4f98'),
    ('bin/shader-replace/a96bb7e19625fc8d.compute.views', 'd978574555e3679ccebc4ad9a757836aa928804ee483191085be7b8ec2065361'),
    ('bin/shader-replace/aeb93e0888250bd3.compute.dxil', 'd7ae005c53c72b0534d3df3460b62bf3745fdcbb238291752010f832940f27c3'),
    ('bin/shader-replace/aeb93e0888250bd3.compute.views', 'bcb0bcdc4b73fb4cfd9268c1a4de907394b922de990cf7bafa27958d8b8115fb'),
    ('bin/shader-replace/afeea48bbb9913ad.compute.dxil', '358a7fb703276e91abf008b73746e24b39848b8a0480826742f3ea6a85a0b5dc'),
    ('bin/shader-replace/afeea48bbb9913ad.compute.views', 'b21b165b9ca974373b70c08573c38ce8457925dccc9e2b7d36a4f23a2dbba610'),
    ('bin/shader-replace/b0f711280e298008.compute.dxil', '6a407317c2b930628fa21425026644cc0d0dba02ed73f360e2ed525106ade480'),
    ('bin/shader-replace/b0f711280e298008.compute.views', 'eafd915b372154891e8a8972b04dd6ad5ade03ee151a2ce4d497f86f660d15cb'),
    ('bin/shader-replace/b1e1f8b58b12a8bb.compute.dxil', '4225c037d3da9a6bacd1f09e491b9d34024b1b4fce4522944bf4e13930323866'),
    ('bin/shader-replace/b1e1f8b58b12a8bb.compute.views', '75620c505692974a7fe088f78f4034db307c7ccb823477555afd0804a35258d6'),
    ('bin/shader-replace/b1eb5db361c10621.compute.dxil', '376922a7b24e0776207cd50687d7d7e70a37c714ae9479d0fce0c8c0199b4356'),
    ('bin/shader-replace/b58eb3ca6ee46427.compute.dxil', '13cdcc45c6f4cf4a9c41562da06d046f705d94d4bd97cfbbd7d912d01dd23c9f'),
    ('bin/shader-replace/b58eb3ca6ee46427.compute.views', 'ef51106a7e4d434224cbc6ca94d441c1a76a22c0bbd2acdf470e68788b80bc46'),
    ('bin/shader-replace/b8f3f7979d6bbc50.compute.dxil', 'e94226343b3d829f928b4ffcd83693c5d36508b5304370b3556083a62d2d4f66'),
    ('bin/shader-replace/b96880482a17f632.compute.dxil', '4700716e8d9f515447b2a701444b5a659ab5815fd9be218b95695ca45afa5c86'),
    ('bin/shader-replace/be1e7049f0bd75d0.compute.dxil', 'b158c756132736091f6266de2ee9ac544d2899b0fb78a864e75164ac54dfd404'),
    ('bin/shader-replace/be1e7049f0bd75d0.compute.views', 'a7ba78180833b496085a59299d7b3cc6f94ac833f6e0676cba60761ab9b0f0a4'),
    ('bin/shader-replace/be59cd593738e557.compute.dxil', '0a3f5386df7b42ac51bab0aae173290630948ab88f190a6fadf5db414f21089f'),
    ('bin/shader-replace/be59cd593738e557.compute.views', 'a6f86a0caa0f06a5f343daaf510f43aaa47d851f916d8b4c769691174ccdc96a'),
    ('bin/shader-replace/c07823591d4c66c0.compute.dxil', 'a21339f5de557d740de34cec1420128ad2b34665c1e7477f09f18160fccb2192'),
    ('bin/shader-replace/c2d3fdeffa839418.compute.dxil', '9164b310e55159117e4ca322e743f4513f7631f6cc6b24b0b54019b28649b525'),
    ('bin/shader-replace/c2d3fdeffa839418.compute.views', '88de9a33971c12d67111e4393dc358d1195a679b488dc97f37f0bbd1c95dbfc3'),
    ('bin/shader-replace/c3f65a5eb6b8cbb3.pixel.dxil', '1294af1fc5f21c6b7b3a36aa3f425ce86584d916d1f83138b42573c843471200'),
    ('bin/shader-replace/c4183d3cbee28e8e.compute.dxil', 'afa6ab64e3ee5e4fd35a66d9cabc379f207cb3b961e4a5bf07dae6025c188ba8'),
    ('bin/shader-replace/c44697c4f620d86e.compute.dxil', 'b158c756132736091f6266de2ee9ac544d2899b0fb78a864e75164ac54dfd404'),
    ('bin/shader-replace/c44697c4f620d86e.compute.views', 'a7ba78180833b496085a59299d7b3cc6f94ac833f6e0676cba60761ab9b0f0a4'),
    ('bin/shader-replace/ca91c1392fd098a4.compute.dxil', 'bba8c1a2b9e0ef678ec204f74a7713d6025a9c3737add3c1c0451188f60bfd72'),
    ('bin/shader-replace/ca91c1392fd098a4.compute.views', '46791609a63699e676c3c0321528cfdd95d622ed2a736a83b06aac08afa58bde'),
    ('bin/shader-replace/caf96a3229145fa6.compute.dxil', 'b0bf921d865f3eaae7ff6949a509c6000857ac4a2c044fa4cf54c727614f8402'),
    ('bin/shader-replace/caf96a3229145fa6.compute.views', '090d63a6dcd101bfc55981abd0f462f12aa185a3f38498c21fdeae2e723f83c3'),
    ('bin/shader-replace/d3c330847c597f3c.compute.dxil', 'b85b8ca0c4677a13aaf6c15248a152688fd07ff1f03015a108fb295e141baad1'),
    ('bin/shader-replace/d50c03da6d935d87.compute.dxil', '0d8a7564910d1ff8da66ee7add4cba95a50a5a973097f1b60da4726da7f9cda4'),
    ('bin/shader-replace/d50c03da6d935d87.compute.views', '501409ad5b1e97399fdf86c1b163e9cfd5fd8c057c6bcae949a1ae6108e5b6ee'),
    ('bin/shader-replace/d5f6125b52723fc9.compute.dxil', 'bba8c1a2b9e0ef678ec204f74a7713d6025a9c3737add3c1c0451188f60bfd72'),
    ('bin/shader-replace/d5f6125b52723fc9.compute.views', 'fca72df707d143ab68051297672ab981236d9b47b4ecd957cb1e6ed585835d76'),
    ('bin/shader-replace/d72397c79be4bd1a.compute.dxil', 'edf05292e066fb1ab5b8074913ca3ada31521f9c93ee79f5eae3a8acdc37e0ef'),
    ('bin/shader-replace/dbdbf36298727135.compute.dxil', '6c1e23173693af2306e157c6d12ef724358b819f7f049e7359b3a0d7e0368e31'),
    ('bin/shader-replace/dbdbf36298727135.compute.interface', 'd2a68657eb4e9b034a15b8ee5a6249cd0091ae5d1397d9613e65cc39f8b919e8'),
    ('bin/shader-replace/dbdbf36298727135.compute.views', '8fc2be7d727c1305401f3636e2af3d63c8bbddba60f74ee2bd6022b780596d08'),
    ('bin/shader-replace/e4a9f58e3acfcf7b.compute.dxil', '2b083d14b468d2c4d7bc40d24ea756ed14ac9559cef5930ac44229433f648b6b'),
    ('bin/shader-replace/e8c962358d862e3f.compute.dxil', '18d3507dc7f19f2bf6cfae5e64e0aab7f1c3c55e368b2eb66f1b5938b3487c32'),
    ('bin/shader-replace/e8c962358d862e3f.compute.views', '35c0ff6f8ec48a7eb8fa82281441a835a5da5e3095049ff4802b1bd0411a3c0f'),
    ('bin/shader-replace/e9c39e7efe3c508d.compute.dxil', '9606773cc2608126048944efd8c40a340ab8a332a5b2eb9ac40c9b3a1766f4aa'),
    ('bin/shader-replace/e9c39e7efe3c508d.compute.views', 'c30c2ad58a1892e8745c9b3f8c02b47004a3c4ed7c2d766a2a948559c3a151b7'),
    ('bin/shader-replace/ecbdc68c0c21db6f.compute.dxil', '0a8850fa2d9f2cb115ecd0d82138f6872566dc97bb74de4791e6805113246005'),
    ('bin/shader-replace/f22a76fcb967ee59.compute.dxil', '7350f70b97d02e07f93dd505c2f142e1a665c6225df512b13626743dcaa4a8b7'),
    ('bin/shader-replace/f22a76fcb967ee59.compute.views', '1565712af5fdb73179514b98d63cd0c099867ed5b3f7ba0074bb244fef00bc7f'),
    ('bin/shader-replace/f607780aa8e502d0.compute.dxil', '86c89d1d0c8776043ff1297347569d2b7ca1fc7f6f7b688fc5db422039975821'),
    ('bin/shader-replace/f607780aa8e502d0.compute.views', '9ced871622a18c9f3ea08c9330a322e39c6338052072515118bb25d2cbbc5022'),
    ('bin/shader-replace/f656e96a62bb116b.compute.dxil', '2ff095ec944d5376ad09a6c41124a45d977f68d154177ad1509d0290f2483623'),
    ('bin/shader-replace/f656e96a62bb116b.compute.views', '4b3bd30493f945082e3d939a41cbc48df9bb8498baca0d91b9f010b3fbe33645'),
    ('bin/shader-replace/f76abe011ea678b3.compute.dxil', '245f06cd3e9cd173c0118633514b51d198e73c18743254b828a7e2fd71ef078d'),
    ('bin/shader-replace/f76abe011ea678b3.compute.views', '26b560e741df596114dc81cf5b8374f3226443172b716a143579ac6824868618'),
    ('bin/shader-replace/fb515ca95d694c18.compute.dxil', 'e4c0cbc115d0df36b58d1b429f4a77cd1ce262d82254d6dea847375ce92ed248'),
    ('bin/shader-replace/fb515ca95d694c18.compute.views', 'e25e31d21f0e1432138beb36c2fafd4605bbf469c2bfb2d85e0fae2eb1c5e25d'),
    ('bin/shader-replace/ffd9788ba9fec033.compute.dxil', 'a24fabab7abe1a3db2dc314dd5fce4ddde8912ba7710e11774f1a421720fde39'),
    ('bin/shader-replace/ffd9788ba9fec033.compute.views', 'c0ef0cc6c2cfc7f986b51f9eb8686889e66981e27eb6959a2fd0b0cc732f6488'),
    ('bin/shader-replace/heap-2097152/002e93a6cc2aa355.compute.dxil', 'e89f164e40d09b77ee6cdf50824d49572d236a3e7758c3628e4a7ef5b429b949'),
    ('bin/shader-replace/heap-2097152/02737aba304c298a.compute.dxil', '9a0d157928fcff822987764d10112c6ddb44df9f6b72114e3603a110a037a79d'),
    ('bin/shader-replace/heap-2097152/07c93bfb77fecebb.compute.dxil', 'fc7fd12708f603cc0ee112ed79fb161d0ddc4f8a81d5390e0334b875839cc9ab'),
    ('bin/shader-replace/heap-2097152/07fb4c723c4241ed.compute.dxil', 'afd19c172fd377ceccdbae3c499650e92b60fe7d44360f44d160aa2118293df8'),
    ('bin/shader-replace/heap-2097152/0873f80dd84a3c5c.compute.dxil', 'b7183648eb814be79e48f24e4bef5c391d546c41993bea011933055571f5a42e'),
    ('bin/shader-replace/heap-2097152/08e50a381bf0a55d.compute.dxil', '30931ebb1258a06e1ab09c2d631eef3091857ec843da575ba5c32ab04de95a44'),
    ('bin/shader-replace/heap-2097152/0e64f14fae060d04.compute.dxil', '31929896727c9173f54a2f3eac50bcc665b53c786f40aedeae94251eeb155934'),
    ('bin/shader-replace/heap-2097152/0f9382de73901605.compute.dxil', '5f27d0226f03c19233d617d46b35b9dac4c2880dd3676e0e5a00c1998450c1c0'),
    ('bin/shader-replace/heap-2097152/0fa0a1fcb90a8d21.compute.dxil', 'd42524d50de90d223d7dfda8f6b3aaf46b8c8fc9f9b2c17cef33ad6db267702e'),
    ('bin/shader-replace/heap-2097152/1250dc0656b3c091.compute.dxil', 'f4912136d0f7199bb7c26222f5ad1f9db0a176f0e31b80939abb7fb9b4367caa'),
    ('bin/shader-replace/heap-2097152/136986812880cead.compute.dxil', '61f754185a2f23a755f070fb9e4b9765cb0c95888d1c88333e461d1b1e573c16'),
    ('bin/shader-replace/heap-2097152/17829ac71aab4e8d.compute.dxil', 'b25e96cb944a920576b68981f0f2fafcace5d9b7ded2ab4fa66c04b514068aa0'),
    ('bin/shader-replace/heap-2097152/191ecaed66eea3b1.compute.dxil', '650cd4036b4f619f6da04aa835e37af2b23b10ec0a429f27d8e9d809787fbc8f'),
    ('bin/shader-replace/heap-2097152/1aa247ed3653b616.compute.dxil', '9a92a4f00117d02c29ff9de1e3b42bd7542e20990768b3ef195863f205a53f5d'),
    ('bin/shader-replace/heap-2097152/1f1fbd86759b3da2.compute.dxil', '09c4b59f1b3560b20829039a5c089dc606f1ad6ecaf764fbe47e9443bbb3f903'),
    ('bin/shader-replace/heap-2097152/221925bf9ed4e06e.compute.dxil', 'ef7fe616083b4e545a0b69b4ebdd0b35a67526572a31963adfe0b94290fbf8f7'),
    ('bin/shader-replace/heap-2097152/22f3f0f74693bff9.compute.dxil', '47df0394a06dde1a8e4e5902446bd5b53b10cf3fe23a5fb08853fe71e5c8af14'),
    ('bin/shader-replace/heap-2097152/2561af9577c47289.compute.dxil', '42f1d19472102cda902fd7c086158dde0cc37c493554667c48582bda20d0c054'),
    ('bin/shader-replace/heap-2097152/306e8053bb5c7b83.compute.dxil', '99ca4006955de27b1e23fb87639ba2e7f6597937455b8040985265c2100b156b'),
    ('bin/shader-replace/heap-2097152/32ed072b9f845048.compute.dxil', 'f0f93f142e11fd5b3e4e9f39e969c25b7f0650d45f6c40102e5edb905be04217'),
    ('bin/shader-replace/heap-2097152/3592426e3e9142d8.compute.dxil', 'c0027c49187b8bf2de5b12e3c1d639f66f4bc2d313c4f083fbb9886f247d7fdc'),
    ('bin/shader-replace/heap-2097152/36f04a4ed0ad1d9b.compute.dxil', 'cfc95fa43fb8266ec149e3290addb83763c92e74aa30e6b55a512579ee04ff55'),
    ('bin/shader-replace/heap-2097152/381ef16494cc782d.compute.dxil', '52b03d4b418c94391467a8555e28cac250ff4ec5168e20e342550296d2405d20'),
    ('bin/shader-replace/heap-2097152/3adb6fc86da11a5b.compute.dxil', '9786d7c35b130cfe343e12af1b545da8afbd2c4ea6378f2e70c4675c7f8fbde8'),
    ('bin/shader-replace/heap-2097152/3d121c93c7f9a057.compute.dxil', '5338e2fed12f9425afeadf5902e8b2f462e98c538bb246f9ff31ef55b7ef2be7'),
    ('bin/shader-replace/heap-2097152/41d9434155880e8a.compute.dxil', 'e7042969d56108262954765b0d01626b1275065d58317c62afae497cf76faf08'),
    ('bin/shader-replace/heap-2097152/43ce3255529b200a.compute.dxil', 'fa8983f9017fabd88269ff440cde6e0b377246e2ce7a3511345dee6080c350d9'),
    ('bin/shader-replace/heap-2097152/47c46db387f30d7e.compute.dxil', 'd8ac22d96a862e4a3525e69d112529e59c313a1e9756e1dd642d5c01f358a916'),
    ('bin/shader-replace/heap-2097152/4e816e1ef600ddcf.compute.dxil', '076a88c8c28291f80230d29ddc6e416d3fce640d364f88b5f337b531be6bc775'),
    ('bin/shader-replace/heap-2097152/51ada146938b49a2.compute.dxil', '1f6e53107e0b3de4bfa33a0313e60e308c0416d9709e88ae8cdde60e46c321d7'),
    ('bin/shader-replace/heap-2097152/534b3645dd344ab2.compute.dxil', '4b4da7f32bdb579629e67c1a859b181f201df31e60a1a812a9393d73ff0e0379'),
    ('bin/shader-replace/heap-2097152/559d9f0184e15fe3.compute.dxil', '7529c0940980f07503f4183356365a103686bdbd8f43a583682bbc18584af3ca'),
    ('bin/shader-replace/heap-2097152/5f13c9550dc4ab39.compute.dxil', '9642d301de535decf4d990db70d004d195a125f2973b88fc4e4cac2a9c66c3c7'),
    ('bin/shader-replace/heap-2097152/645f920002a6a43f.compute.dxil', '8d215bfed80b1b0dedec7cd2944abb491c9c8cd16f6f99dce27327acbf285dd1'),
    ('bin/shader-replace/heap-2097152/6871d6e4b3ac9a10.compute.dxil', 'f067be8d642dfda272ed062325946d7a0bee5155365ecf68906b4585fa3d44e1'),
    ('bin/shader-replace/heap-2097152/693d1d787d4a22eb.compute.dxil', '6c65ba1d0bb4f6f4c71443e463905022b0a68a25f54ee4fa8033210a49b7e66e'),
    ('bin/shader-replace/heap-2097152/6d7fe7745ab9c6d8.compute.dxil', '4ecad9c4a70639ef24ff0ab5c51e1cac81844f9b5c72e421d657982ee694e008'),
    ('bin/shader-replace/heap-2097152/7c1419b5888b6d38.compute.dxil', 'c04a6b9d80c31ddaabb544a4ef3ba233b846ef7a01eec99229b3d3cbecc99541'),
    ('bin/shader-replace/heap-2097152/7c649c422f6208e4.pixel.dxil', 'aab5f9c6e057667dcc72291e819e4d50bc461e50067d7d75616010186f8798f1'),
    ('bin/shader-replace/heap-2097152/7ec122fc9eedf367.compute.dxil', '508445ced3559e3be799e94dbadd98e24f33ea28fb857f2045cc30823ed41890'),
    ('bin/shader-replace/heap-2097152/813783478ebb80e6.compute.dxil', '09952ddba367794a5f004bf4118a33649a436ff929ab47353f9d83a21078932e'),
    ('bin/shader-replace/heap-2097152/881646f629ed5b13.compute.dxil', '05dee8bd9565e6db411b526bc4df03e89d9c2985e307ce231d59ef2290534e7a'),
    ('bin/shader-replace/heap-2097152/8e5d070d8d4793ea.compute.dxil', '178b1b25db3880ef92f922aac27378b2530d42179d4cb0666990f3cd5fa7b85d'),
    ('bin/shader-replace/heap-2097152/926c46bab3b86bd6.compute.dxil', 'e6d31be0f0c6f4f8852b8fa071a9fb0dbd98715485493ace09f1d779c4047e7e'),
    ('bin/shader-replace/heap-2097152/96ccb14ef981fd85.compute.dxil', '98c61744b32f0edff1b7e9939340027df5f7d93987e981511bbc66d0b07816b0'),
    ('bin/shader-replace/heap-2097152/9701445db7a7e2f9.compute.dxil', '968a0b2b285e4c08520138bb92fada6f4974e1a1e49f69c77d9f079879742eb5'),
    ('bin/shader-replace/heap-2097152/9ac4b1d124bf5473.compute.dxil', '53f19be021f69740275e7f36a56afea6f4422670232e1feb6d237398bc2e79ba'),
    ('bin/shader-replace/heap-2097152/9ad3577822ed8af2.compute.dxil', 'cb58d72c740cf015302e99145502aa41a5a9e81d8e8392b731b283bcddae1d03'),
    ('bin/shader-replace/heap-2097152/a10179ab7eda0dc3.compute.dxil', 'c7d2beca3fdc6b5fb3cdb3810a4d5f5a9904334e703fbe032bcda627fd7a8ee1'),
    ('bin/shader-replace/heap-2097152/a1b20bc47e3c9597.compute.dxil', 'edc243e60fcb12538037a81a6e7e77bb804104f583882465c36ab87ba64e56b4'),
    ('bin/shader-replace/heap-2097152/a1bf269d5b19f025.compute.dxil', '0b0ceb2ba42ba2003cb5d4af0c78ee4b14ba517e1f9de718488fe4ae4d76e29e'),
    ('bin/shader-replace/heap-2097152/a41f0b553a07e79d.compute.dxil', 'b1131d067dfa16a3ab3606518e05af8f95d25c03abdab479c29097bddad360be'),
    ('bin/shader-replace/heap-2097152/a74a0746279f960d.compute.dxil', '028e69783f84c84d1aea4f8bcc9f57cbacc3076d29a7720a9db299b6246c32aa'),
    ('bin/shader-replace/heap-2097152/a96bb7e19625fc8d.compute.dxil', '36e6a455654d762407a8a76ce05c5debc0db6310cdfedd8c9b3f9c4c3171571d'),
    ('bin/shader-replace/heap-2097152/aeb93e0888250bd3.compute.dxil', '60df2a6184b2234b6d6a223aacf4bbdd8017714ebc3335f46e43a2de39aa1029'),
    ('bin/shader-replace/heap-2097152/afeea48bbb9913ad.compute.dxil', '0f07a270b88510f881e2ad4f663e980c1c8a211dfc701bc90130fcadce8f4189'),
    ('bin/shader-replace/heap-2097152/b0f711280e298008.compute.dxil', '722e875d6fb7b6a578ac19d6b21b207fdcf27b3194d7603b28c7a9b54ce0d180'),
    ('bin/shader-replace/heap-2097152/b1e1f8b58b12a8bb.compute.dxil', '6cfe403cdfc470dd527ac9a965e9189221a1aa77110b4809809d8fd83d6d9214'),
    ('bin/shader-replace/heap-2097152/b1eb5db361c10621.compute.dxil', 'd78b82f5a8bf1de6b338c1772f4212da1c0b8abdbf572ae09b306116e96c6f43'),
    ('bin/shader-replace/heap-2097152/b58eb3ca6ee46427.compute.dxil', 'b25f8438a879b2779c728f66c24c859c7c33754738626264c97214dab9816563'),
    ('bin/shader-replace/heap-2097152/b8f3f7979d6bbc50.compute.dxil', '28c2cce78829cfb3bc112e7d0a9187837c4cbba16d9a0a06d688036656a6fab7'),
    ('bin/shader-replace/heap-2097152/b96880482a17f632.compute.dxil', '0106c153a33aff3cf430b5114a9b67281024e15831b8d1b75c7b50df5feecbc6'),
    ('bin/shader-replace/heap-2097152/be1e7049f0bd75d0.compute.dxil', 'eabda248f4f594cfd739c9dcd6bae89a90bcb65f3bb11c3a389c438a167389c5'),
    ('bin/shader-replace/heap-2097152/be59cd593738e557.compute.dxil', '0c8fd431bcdd8c36aec5135274d1928f5206238babaefd3d15950e46b6ae2b16'),
    ('bin/shader-replace/heap-2097152/c07823591d4c66c0.compute.dxil', 'cbdf4261d427c763ef6cf82abca2ec28f43bec9ba8352194e756f7db2c88de91'),
    ('bin/shader-replace/heap-2097152/c2d3fdeffa839418.compute.dxil', '3ab7d3c6fea3d2c9fc4ad5db69ec98984e517ef0f9d801071507ca9f0b35ed95'),
    ('bin/shader-replace/heap-2097152/c3f65a5eb6b8cbb3.pixel.dxil', '0e79b5585da0a69dd321153181484b07c7507bb2c2813f4f2fdde95535d8742d'),
    ('bin/shader-replace/heap-2097152/c4183d3cbee28e8e.compute.dxil', '9d1f2fa14ae67e62100ce75e0f74b3c20597a7cb975267c0b72d224b226fa002'),
    ('bin/shader-replace/heap-2097152/c44697c4f620d86e.compute.dxil', 'eabda248f4f594cfd739c9dcd6bae89a90bcb65f3bb11c3a389c438a167389c5'),
    ('bin/shader-replace/heap-2097152/ca91c1392fd098a4.compute.dxil', '0ad77acc565233c06b24fe578efbf44f2a6a4a861f42a2f792016d7672440a92'),
    ('bin/shader-replace/heap-2097152/caf96a3229145fa6.compute.dxil', 'db4956dc87460b9861cd07b6f0d6a836d40a8e682e92be1cb4b5a6a1df8d15c5'),
    ('bin/shader-replace/heap-2097152/d3c330847c597f3c.compute.dxil', '1ce4854dbab8f058e90fa8df8216c7b692f8e3cc1800d712acf04924c140e52a'),
    ('bin/shader-replace/heap-2097152/d50c03da6d935d87.compute.dxil', '13612479224a76901948daa143ea7aa0a8dd0d75e37d35c8b5ffbaf0c8663bcc'),
    ('bin/shader-replace/heap-2097152/d5f6125b52723fc9.compute.dxil', '0ad77acc565233c06b24fe578efbf44f2a6a4a861f42a2f792016d7672440a92'),
    ('bin/shader-replace/heap-2097152/d72397c79be4bd1a.compute.dxil', '3add24311f629bdca8e6513bf4da49ce3d983ce1a602318918483a78e487381a'),
    ('bin/shader-replace/heap-2097152/dbdbf36298727135.compute.dxil', '072bc0b860caf968f352d57e021ede4d38923b3d3db27c3b938027c82eda6731'),
    ('bin/shader-replace/heap-2097152/e4a9f58e3acfcf7b.compute.dxil', 'cd2bf87482f37bacce9952777b0576fc18218e8c6ddc85506e4c2a86c96fffc8'),
    ('bin/shader-replace/heap-2097152/e8c962358d862e3f.compute.dxil', '5414bd2cde5665a2357b4a1ef2df1c5686a4b7030380111aeed55e1e874aa6fc'),
    ('bin/shader-replace/heap-2097152/e9c39e7efe3c508d.compute.dxil', '6a6fef87e068265bb91e018120cb871c4605f2d0782e4f161499cb7aef6d6ef8'),
    ('bin/shader-replace/heap-2097152/ecbdc68c0c21db6f.compute.dxil', '1be90768ae675b4e499b49b181dda168fb93ba6a91f06bb5da55c1a4ebf737f7'),
    ('bin/shader-replace/heap-2097152/f22a76fcb967ee59.compute.dxil', '824b860efa0d3a798e8fd23e24189d6533810d604fbac20e2d68558f3d11594c'),
    ('bin/shader-replace/heap-2097152/f607780aa8e502d0.compute.dxil', 'f9ec9ce63a9e724a18f936bed10cd006706abb6c5d8963a16e43436b0c46dc90'),
    ('bin/shader-replace/heap-2097152/f656e96a62bb116b.compute.dxil', 'a125a8fca7b445a9a1e3c8298c4d58df37cb946a1276e8e3e0427de20e67e7f6'),
    ('bin/shader-replace/heap-2097152/f76abe011ea678b3.compute.dxil', '5f27d0226f03c19233d617d46b35b9dac4c2880dd3676e0e5a00c1998450c1c0'),
    ('bin/shader-replace/heap-2097152/fb515ca95d694c18.compute.dxil', '531e5f4b80c72d19fcb5be7578d8123035a43181423ff348c77ac22b3d8b87cd'),
    ('bin/shader-replace/heap-2097152/ffd9788ba9fec033.compute.dxil', '79c3f6acad737da37112fde91c9fdba4163636c9dde96f7d9f13c1ac77ab8008'),
    ('bin/shader-replace/nvidia-od/191ecaed66eea3b1.compute.dxil', '872a4ab22ce0bf38a42fa9918003ba2f5c50282ed4cb8379e471f4e1a26077ad'),
    ('bin/shader-replace/nvidia-od/heap-2097152/191ecaed66eea3b1.compute.dxil', '98d77a2376cbd4266f95d2cadcb2dc37255992bae8dd1d1cebdbfd5b6be8b4d7'),
    ('bin/vcruntime140.dll', '184146852727a9db4eea06178716bec3cdbb1015c911f6b0f915b184ad7775b2'),
    ('bin/vcruntime140_1.dll', 'e6bfb3662ab4b1969a73441dbe35c96d51441b6bff8cf1fe7430bd5b246ca605'),
]


def require_compatible(sha,candidate):
    if sha == RC126:
        require_companions(RC126_COMPANIONS)
        return
    known=KNOWN_BUILDS.get(sha)
    if known and known[0].startswith("DelusionFix "):
        raise ValueError("这是 D 组 EXE，不能覆盖 L 组。")
    if sha == "cb992ae9a72b8b2f34d681796bf3fdd59bf88f9ea70cad04a57653709dac1081":
        require_companions(RC131_3_COMPANIONS)
        return
    if sha in VERIFIED_OFFLINE:
        return
    if sha==CURRENT_RELEASE_HASH:
        require_companions(OFFLINE_COMPANIONS)
        return
    try:
        KNOWN_BUILDS[sha]=official_package(candidate,sha)
    except (OSError,TimeoutError) as exc:
        raise ValueError("暂时无法从 GitHub 核对这份 EXE；请联网重试，或使用已验证的官方版本。") from exc

def check_community(candidate, sha):
    # These are family indicators, not a security guarantee or a version whitelist.
    known = KNOWN_BUILDS.get(sha)
    if known and known[0].startswith("DelusionFix "):
        raise ValueError("这是 D 组 EXE，请用 D 组工具箱。")
    with candidate.open("rb") as handle, mmap.mmap(handle.fileno(), 0, access=mmap.ACCESS_READ) as data:
        markers = (b"LARP_CACHE_DIR", b"LARP_DATA_DIR", b"--stream-budget", b"--console")
        if sum(data.find(m) >= 0 for m in markers) < 3:
            raise ValueError("无法识别为兼容此工具箱启动方式的 LARP EXE；请使用作者配套的整包。")
    for relative in ("SDL3.dll", "D3D12/D3D12Core.dll"):
        required = ROOT / "bin" / relative
        if not required.is_file():
            raise ValueError(f"本便携包缺少运行库：{relative}，请先补齐。")
        plain(required)


def copy_windows(source, target):
    # Copy data and Windows streams (including existing Zone.Identifier).
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    copy_file = kernel.CopyFileW
    copy_file.argtypes = [ctypes.c_wchar_p, ctypes.c_wchar_p, ctypes.c_int]
    copy_file.restype = ctypes.c_int
    if not copy_file(str(source), str(target), 1):
        raise ctypes.WinError(ctypes.get_last_error())
    if not os.access(target, os.W_OK):
        target.chmod(0o666)


def prepare_build_info(stage, sha, community=False):
    """Describe the installed EXE only, without executing it or trusting its name."""
    report = ROOT / "构建信息.txt"
    if report.exists() or report.is_symlink():
        plain(report)
    known = KNOWN_BUILDS.get(sha)
    title = ((known[0] if known[0].startswith("DelusionFix ") else "LARP " + known[0]) + f" ({known[1]})") if known else "LARP 当前 EXE：版本未识别"
    if community:
        title = "LARP 当前 EXE：本地导入构建"
    if known and report.is_file() and not community:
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
    if community:
        lines.append("本地导入，不代表已核实构建来源、版本、显卡或着色器兼容性。")
    elif known:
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
    if sys.argv[1:] not in ([], ["community"]):
        raise ValueError("未知的更新模式。")
    community = True
    if community:
        print("本地导入 LARP EXE：不联网、不核对来源哈希。仅替换 EXE，不执行文件，不导入 DLL 或着色器。")
    else:
        print("官方更新：按内容核对上游发布及配套文件；社区构建请选「导入社区版」。")
    raw = input("EXE 路径（直接回车取消）：").strip().strip('"')
    if not raw:
        return
    given = Path(raw)
    candidate = given.resolve()
    verify_larp(candidate, given.name)
    candidate_digest = digest(candidate)
    if community:
        check_community(candidate,candidate_digest)
    else:
        require_compatible(candidate_digest,candidate)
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
            with tempfile.TemporaryDirectory(prefix=".larp-info-", dir=ROOT) as tmp:
                publish_build_info(*prepare_build_info(Path(tmp), old_digest, community))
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
            copy_windows(active, old)
            if digest(old)!=old_digest or digest(active)!=old_digest:
                raise ValueError("现有 EXE 刚被改动，请再试。")
            idle(active)
            backup_dir=ROOT/"update-backup"
            backup_dir.mkdir(exist_ok=True)
            plain(backup_dir)
            os.replace(old,backup_dir/"larp.previous.exe")
            report, info, title = prepare_build_info(stage, new_digest, community)
            replace_active(new, active)
            try:
                publish_build_info(report, info, title)
            except OSError as exc:
                raise ValueError("EXE 已替换，但构建信息无法写入；检查文件权限，再拖入同一 EXE 补写。") from exc
        print("替换完成。存档、设置与缓存未改动；若新版要求，首次启动会重新预热。")
        if community:
            print("仅在下次主动启动游戏时使用。若作者提供配套 DLL 或着色器，请用其对应整包。上一份 EXE 位于 update-backup/larp.previous.exe。")
    finally:
        lock.close()
        (bindir/".larp-exe-update.lock").unlink(missing_ok=True)

if __name__ == "__main__":
    try:
        main()
    except (Exception, KeyboardInterrupt) as exc:
        print(f"未完成：{exc}")
        raise SystemExit(1)
