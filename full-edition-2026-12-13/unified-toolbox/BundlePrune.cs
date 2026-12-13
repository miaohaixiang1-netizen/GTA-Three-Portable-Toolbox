using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

internal static class BundlePrune {
    internal static readonly string[] Relative={
        "LARP","DelusionFix","JAXE","Darner",
        @"统一工具箱源码\共享组件\033-V7.0.6",
        @"统一工具箱源码\LosslessScaling","MiniXS","VODKA"
    };
    static readonly string[] Labels={"LARP（L 组）","Delusion（D 组）","JAXE（J 组）","Darner","033 插帧","小黄鸭（便携内置）","MiniXS","VODKA","vodka-mvfg"};
    const string RecoveryName="便携工具箱已移除";
    static readonly string[] BusyNames={"larp","larp-trainer","larp-coop-local","larp-xefg","delusion","delusion-zh","jaxe","darner","game_scarlett_master","losslessscaling","MiniXS","VODKA","vodka-mvfg","vodka-nr-mvfg","larp-dlssnr-official","larp-df-dlssnr-official"};
    static string Canonical(string path){return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);}
    static bool Under(string child,string parent){return child.StartsWith(parent+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);}
    static void RejectLink(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("检测到链接或挂载点，未移动："+path);
    }
    static void CheckAncestors(string path){
        for(var item=new DirectoryInfo(path);item!=null;item=item.Parent){
            if(!item.Exists)throw new DirectoryNotFoundException("目录不存在："+item.FullName);
            RejectLink(item.FullName);
        }
    }
    static bool Busy(){
        var procs=Process.GetProcesses();
        try{return procs.Any(p=>{
            try{string n=p.ProcessName;return n.StartsWith("033",StringComparison.OrdinalIgnoreCase)||
                BusyNames.Contains(n,StringComparer.OrdinalIgnoreCase);}
            catch(InvalidOperationException){return false;}
            catch(System.ComponentModel.Win32Exception){return false;}
        });}
        finally{foreach(var p in procs)p.Dispose();}
    }
    internal static string MoveOut(string baseDir,int item){
        if(item<0||item>=Relative.Length)throw new ArgumentOutOfRangeException("item");
        string root=Canonical(baseDir);
        if(Directory.GetParent(root)==null)throw new IOException("不能在磁盘根目录执行精简。");
        CheckAncestors(root);
        string source=Canonical(Path.Combine(root,Relative[item]));
        if(!Under(source,root))throw new IOException("移除目标不在便携包中。");
        CheckAncestors(source);
        var pending=new Stack<string>();
        pending.Push(source);
        while(pending.Count!=0){
            string parent=pending.Pop();
            RejectLink(parent);
            foreach(var entry in Directory.EnumerateFileSystemEntries(parent)){
                string path=Canonical(entry);
                if(!Under(path,source))throw new IOException("移除目标中存在越界路径。");
                var attr=File.GetAttributes(path);
                if((attr&FileAttributes.ReparsePoint)!=0)throw new IOException("移除目标中存在链接，未移动："+path);
                if((attr&FileAttributes.Directory)!=0)pending.Push(path);
                else if(Path.GetFileName(path).StartsWith("game_scarlett_master",StringComparison.OrdinalIgnoreCase)&&
                    Path.GetExtension(path).Equals(".exe",StringComparison.OrdinalIgnoreCase))
                    throw new IOException("此目录包含游戏本体，未移动。请先把游戏本体放到便携包外。");
            }
        }
        string parentRoot=Directory.GetParent(root).FullName;
        string recovery=Canonical(Path.Combine(parentRoot,RecoveryName));
        if(!Under(recovery,parentRoot)||Under(recovery,root)||String.Equals(recovery,root,StringComparison.OrdinalIgnoreCase))throw new IOException("恢复目录无效。");
        if(Directory.Exists(recovery))CheckAncestors(recovery);else Directory.CreateDirectory(recovery);
        CheckAncestors(recovery);
        string record=Canonical(Path.Combine(recovery,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,12)));
        if(!Under(record,recovery)||Directory.Exists(record))throw new IOException("恢复目录已存在。");
        Directory.CreateDirectory(record);
        CheckAncestors(record);
        File.WriteAllText(Path.Combine(record,"恢复位置.txt"),"把此目录内的「"+Path.GetFileName(source)+"」文件夹移回：\r\n"+Path.GetDirectoryName(source)+"\r\n相对位置："+Relative[item]+"\r\n",new System.Text.UTF8Encoding(true));
        string destination=Canonical(Path.Combine(record,Path.GetFileName(source)));
        if(!Under(destination,record)||Directory.Exists(destination))throw new IOException("备份目标无效。");
        // One same-volume directory rename; no recursive deletion and no edits outside the exact selected component.
        CheckAncestors(source);
        CheckAncestors(record);
        Directory.Move(source,destination);
        return record;
    }
    static readonly string[] LabelsEnglish={"LARP","Delusion","JAXE","Darner","033 Frame Generation","Bundled Lossless Scaling","MiniXS","VODKA","vodka-mvfg"};

    internal static Button ButtonFor(int item,bool english){
        string label=item==4?(english?"Remove 033":"移除 033"):
            item==5?(english?"Remove bundled Lossless Scaling":"移除内置小黄鸭"):
            (english?"Remove this project":"移除本组项目");
        var button=new Button{Name="RemoveBundle"+item,Text=label,TextAlign=ContentAlignment.MiddleLeft};
        button.Click+=(sender,e)=>{
            for(Control c=button.Parent;c!=null;c=c.Parent){
                var hub=c as UnifiedHub;
                if(hub!=null){hub.RemoveBundleItem(item,english);return;}
            }
        };
        return button;
    }
    internal static int[] ChoiceIds(int count,int firstOptional,int lastOptional,bool includeOptional){
        return Enumerable.Range(0,count).Where(i=>includeOptional||i<firstOptional||i>lastOptional).ToArray();
    }
    internal static void SetAvailability(Control panel,string root){
        bool has033=Directory.Exists(Path.Combine(root,Relative[4]));
        bool hasLossless=File.Exists(Path.Combine(root,Relative[5],"LosslessScaling.exe"));
        foreach(var name in new[]{"Open033Window","RemoveBundle4"})
            foreach(Control c in panel.Controls.Find(name,true)){c.Visible=has033;c.Enabled=has033;}
        foreach(var name in new[]{"OpenBundledLossless","RemoveBundle5"})
            foreach(Control c in panel.Controls.Find(name,true)){c.Visible=hasLossless;c.Enabled=hasLossless;}
    }
    internal static void ConfirmAndMove(Form owner,string root,int item,bool english,Func<bool> working,Action<int> refresh){
        string title=english?"Remove from portable toolbox":"从便携包移除";
        string busy=english?"Exit the game, shader preloading, 033 and Lossless Scaling before removing files.":"请先退出游戏、预热、033 和小黄鸭，并等待维护任务结束。";
        try{
            if(working()||Busy())throw new IOException(busy);
            string label=(english?LabelsEnglish:Labels)[item];
            string message=english?"Remove "+label+" from this portable toolbox?\n\nFiles move to a recovery folder outside the package, including any local saves and settings. This does not immediately free disk space.":
                "将「"+label+"」移出当前便携包？\n\n组内的文件、存档与设置会保留在包外恢复目录。此操作不会立即释放本机磁盘空间。";
            if(item==4)message+=english?"\n\nThis does not uninstall a 033 plug-in already installed into a game.":"\n\n不会卸载已经安装到游戏的 033 插件。";
            if(MessageBox.Show(owner,message,title,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            if(working()||Busy())throw new IOException(busy);
            string record=MoveOut(root,item);
            refresh(item);
            MessageBox.Show(owner,(english?"Moved out of the portable bundle. Recovery folder:\n":"已移出当前便携包。恢复目录：\n")+record,title,MessageBoxButtons.OK,MessageBoxIcon.Information);
        }catch(Exception ex){MessageBox.Show(owner,ex.Message,title,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
}
