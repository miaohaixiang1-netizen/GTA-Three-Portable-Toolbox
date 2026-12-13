using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;

internal static class VodkaBindings {
    sealed class Binding {
        internal readonly string Name, Zh, En, Default, Match;
        internal readonly bool Single;
        internal Binding(string name,string zh,string en,string initial,bool single=false,string aliases="") {
            Name=name; Zh=zh; En=en; Default=initial; Single=single;
            var keys=new[]{name}.Concat(aliases.Split(new[]{'|'},StringSplitOptions.RemoveEmptyEntries));
            Match=@"^(?<left>[ \t]*(?:"+string.Join("|",keys.Select(Regex.Escape))+@")[ \t]*=[ \t]*)(?<value>[^#\r\n]*?)(?<tail>[ \t]*(?:#[^\r\n]*)?)(?=\r?$)";
        }
    }
    static readonly Binding[] Fields={
        new Binding("MoveUp","前进 / 加速","Forward / accelerate","W"),
        new Binding("MoveDown","后退 / 刹车","Back / brake","S"),
        new Binding("MoveLeft","向左移动 / 转向","Move / steer left","A"),
        new Binding("MoveRight","向右移动 / 转向","Move / steer right","D"),
        new Binding("Sprint","独立冲刺键","Dedicated sprint key","none"),
        new Binding("RT","射击（RT）","Shoot (RT)","Mouse1"),
        new Binding("LT","瞄准（LT）","Aim (LT)","Mouse2"),
        new Binding("A","奔跑 / 确认（A）","Run / confirm (A)","Shift, Enter"),
        new Binding("B","换弹 / 返回（B）","Reload / cancel (B)","R, Backspace"),
        new Binding("X","跳跃 / 近战（X）","Jump / melee (X)","Space, X"),
        new Binding("Y","上下车（Y）","Enter / exit vehicle (Y)","F"),
        new Binding("LB","武器轮盘（LB）","Weapon wheel (LB)","Tab"),
        new Binding("RB","掩护 / 载具开火（RB）","Cover / vehicle fire (RB)","Q, Mouse5"),
        new Binding("LS","蹲伏 / 喇叭（LS）","Crouch / horn (LS)","Ctrl"),
        new Binding("RS","回头看（RS）","Look behind (RS)","C, Mouse3"),
        new Binding("Focus","专注 / 特殊动作","Focus / special action","CapsLock, Mouse4"),
        new Binding("Menu","暂停菜单","Pause menu","Esc"),
        new Binding("View","切换视角","Cycle camera","V"),
        new Binding("DpadUp","十字键上 / 手机","D-pad up / phone","Up"),
        new Binding("DpadDown","十字键下","D-pad down","Down"),
        new Binding("DpadLeft","十字键左","D-pad left","Left"),
        new Binding("DpadRight","十字键右 / 互动","D-pad right / interact","E, Right"),
        new Binding("Handbrake","手刹","Handbrake","Space",true),
        new Binding("AircraftYawLeft","飞机向左偏航","Aircraft yaw left","Q",true,"aircraft_yaw_left|YawLeft"),
        new Binding("AircraftYawRight","飞机向右偏航","Aircraft yaw right","E",true,"aircraft_yaw_right|YawRight"),
        new Binding("Headlights","车灯","Headlights","H",true),
        new Binding("QuickThrow","快速投掷","Quick throw","G",true,"quick_throw"),
        new Binding("SwitchShoulder","切换瞄准肩位","Switch aiming shoulder","X",true,"switch_shoulder"),
        new Binding("Dive","潜水","Dive","Ctrl",true),
        new Binding("VehicleAim","载具瞄准","Aim from vehicle","Mouse2",true,"vehicle_aim"),
        new Binding("RightStickMouse","用鼠标控制右摇杆","Mouse as right stick","Alt",true,"right_stick_mouse"),
        new Binding("LookUp","右摇杆上","Right stick up","I"),
        new Binding("LookDown","右摇杆下","Right stick down","K"),
        new Binding("LookLeft","右摇杆左","Right stick left","J"),
        new Binding("LookRight","右摇杆右","Right stick right","L")
    };
    static readonly string[] Common="Mouse1 Mouse2 Mouse3 Mouse4 Mouse5 WheelUp WheelDown Space Enter Esc Tab Shift Ctrl Alt LShift RShift LCtrl RCtrl LAlt RAlt CapsLock Backspace PageUp PageDown Up Down Left Right Insert Delete Home End Semicolon Equals Comma Minus Period Slash Grave LBracket Backslash RBracket Quote".Split(' ');
    static readonly string[] Choices=new[]{"none"}.Concat("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789".Select(c=>c.ToString())).Concat(Common).Concat(Enumerable.Range(0,10).Select(i=>"Num"+i)).ToArray();
    static readonly HashSet<string> Valid=new HashSet<string>(Choices.Concat("LMB LEFTMOUSE RMB RIGHTMOUSE MMB XBUTTON1 XBUTTON2 BACK RETURN LEFT_SHIFT LEFTSHIFT RIGHT_SHIFT RIGHTSHIFT CONTROL LCONTROL LEFT_CTRL LEFTCTRL RCONTROL RIGHT_CTRL RIGHTCTRL MENU LMENU LEFT_ALT LEFTALT RMENU RIGHT_ALT RIGHTALT CAPS ESCAPE SPACEBAR PGUP PGDN ARROW_LEFT ARROW_UP ARROW_RIGHT ARROW_DOWN INS DEL PLUS DOT TILDE APOSTROPHE".Split(' ')).Concat(Enumerable.Range(0,10).Select(i=>"Numpad"+i)).Concat(Enumerable.Range(1,12).Select(i=>"F"+i)),StringComparer.OrdinalIgnoreCase);
    static string T(bool en,string zh,string eng){return en?eng:zh;}
    static bool Unbound(string s){return s.Length==0||Regex.IsMatch(s,@"^(none|unbound|off)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);}
    static bool ValidKey(string s){
        int vk;return (Valid.Contains(s)&&!Unbound(s))||(s.StartsWith("0x",StringComparison.OrdinalIgnoreCase)&&s.Length<=4&&int.TryParse(s.Substring(2),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out vk)&&vk>0&&vk<255);
    }
    static string Normalize(string value,bool single) {
        string valueTrim=value.Trim();
        if(Unbound(valueTrim))return "none";
        var parts=valueTrim.Split(',').Select(x=>x.Trim()).ToArray();
        if((single&&parts.Length!=1)||parts.Any(x=>!ValidKey(x)))return null;
        return string.Join(", ",parts);
    }
    static Regex Line(Binding b){return new Regex(b.Match,RegexOptions.Multiline|RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);}
    static string Read(string text,Binding b) {
        var values=Line(b).Matches(text).Cast<Match>().Select(m=>m.Groups["value"].Value.Trim()).ToArray();
        if(values.Length==0)return b.Default;
        if(b.Single)return values.Last();
        var bound=values.Where(v=>!Unbound(v)).ToArray();
        return bound.Length==0?"none":string.Join(", ",bound);
    }
    static string Merge(string text,Binding b,string value) {
        var rx=Line(b);
        if(!rx.IsMatch(text)){
            string nl=text.Contains("\r\n")?"\r\n":text.Contains("\n")?"\n":Environment.NewLine;
            return text+(text.Length==0||text.EndsWith("\n")?"":nl)+b.Name+" = "+value+nl;
        }
        bool first=true;
        return rx.Replace(text,m=>{
            if(!first)return "# "+m.Value;
            first=false;return m.Groups["left"].Value+value+m.Groups["tail"].Value;
        });
    }
    internal static void Show(IWin32Window owner,string path,bool en,Action ensureIdle,Action<string> log) {
        ensureIdle();
        if(!File.Exists(path))throw new IOException(T(en,"找不到 VODKA 的 bindings.ini，请完整解压工具包。","VODKA bindings.ini is missing. Extract the full toolbox."));
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException(T(en,"不编辑指向其他位置的键位文件。","Bindings that redirect elsewhere are not edited."));
        string original=File.ReadAllText(path);
        var prior=Fields.Select(b=>Read(original,b)).ToArray();
        using(var d=new Form{Text=T(en,"VODKA · 自定义键鼠","VODKA · Customize keyboard / mouse"),StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(630,550),MinimumSize=new Size(530,370),BackColor=Color.FromArgb(245,247,249),AutoScaleMode=AutoScaleMode.Font,Font=new Font("Microsoft YaHei UI",9),ShowInTaskbar=false,MinimizeBox=false}){
            var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(16),ColumnCount=1,RowCount=3};
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,68));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,45));
            var info=new Label{Dock=DockStyle.Fill,Text=T(en,"和游戏 F10 → 控制共用同一份键位。可以选择或输入键名；多键用逗号隔开，none 表示不绑定。建议保留 F1–F12 给工具快捷键。","Shares the bindings used by F10 → Controls. Select or type a key. Separate multiple keys with commas; use none to unbind. Keep F1–F12 for tool shortcuts.")};
            var scroll=new Panel{AutoScroll=true,Dock=DockStyle.Fill,BackColor=Color.White};
            var rows=new TableLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Dock=DockStyle.Top,ColumnCount=2,RowCount=Fields.Length,Padding=new Padding(8)};
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,51));rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,49));
            var edits=new List<ComboBox>();
            for(int i=0;i<Fields.Length;i++){
                var b=Fields[i];
                rows.RowStyles.Add(new RowStyle(SizeType.Absolute,32));
                rows.Controls.Add(new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Text=T(en,b.Zh,b.En)},0,i);
                var c=new ComboBox{Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDown,AccessibleName=T(en,b.Zh,b.En),MaxLength=160};
                c.Items.AddRange(Choices);c.Text=prior[i];edits.Add(c);rows.Controls.Add(c,1,i);
            }
            var footer=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false};
            var save=new Button{AutoSize=true,Text=T(en,"保存","Save")};
            var cancel=new Button{AutoSize=true,Text=T(en,"取消","Cancel"),DialogResult=DialogResult.Cancel};
            footer.Controls.Add(save);footer.Controls.Add(cancel);scroll.Controls.Add(rows);
            layout.Controls.Add(info,0,0);layout.Controls.Add(scroll,0,1);layout.Controls.Add(footer,0,2);
            d.Controls.Add(layout);d.CancelButton=cancel;
            save.Click+=(sender,args)=>{
                try{
                    ensureIdle();
                    if(File.ReadAllText(path)!=original)throw new IOException(T(en,"键位已在别处修改，请重新打开本窗口。","Bindings changed elsewhere. Reopen this window."));
                    string prepared=original;
                    for(int i=0;i<Fields.Length;i++){
                        if(edits[i].Text.Trim()==prior[i].Trim())continue;
                        var b=Fields[i];string v=Normalize(edits[i].Text,b.Single);
                        if(v==null){edits[i].Focus();throw new IOException(T(en,b.Zh+"：输入有效键名"+(b.Single?"（只支持一个键）":"（多键用逗号分隔）")+"。",b.En+": enter "+(b.Single?"one valid key.":"valid keys separated by commas.")));}
                        prepared=Merge(prepared,b,v);
                    }
                    if(prepared!=original){
                        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                        string backup=Path.Combine(Path.GetTempPath(),"GTA-VODKA-bindings-"+Guid.NewGuid().ToString("N")+".ini");
                        // File.Replace backups must live on the same volume.
                        if(!string.Equals(Path.GetPathRoot(backup),Path.GetPathRoot(path),StringComparison.OrdinalIgnoreCase))backup=tmp+".bak";
                        try{File.WriteAllText(tmp,prepared,new UTF8Encoding(false));File.Replace(tmp,path,backup);}
                        finally{if(File.Exists(tmp))File.Delete(tmp);}
                        log(T(en,"VODKA 键位已保存，下次进游戏生效；也可在 F10 修改。","Bindings saved for next launch. You can also edit them in F10."));
                    }
                    d.DialogResult=DialogResult.OK;d.Close();
                }catch(Exception ex){MessageBox.Show(d,ex.Message,d.Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            };
            d.ShowDialog(owner);
        }
    }
    internal static bool Verify() {
        const string raw="# note\r\nSensitivity = 0.135\r\nY = F # enter car\r\nY = J\r\nYawLeft = Q\r\n";
        var b=Fields.Single(x=>x.Name=="Y");var a=Fields.Single(x=>x.Name=="AircraftYawLeft");
        string updated=Merge(Merge(raw,b,"E, Mouse4"),a,"Z");
        return Read(raw,b)=="F, J"&&Read(updated,b)=="E, Mouse4"&&Read(updated,a)=="Z"&&updated.Contains("# note\r\nSensitivity = 0.135\r\nY = E, Mouse4 # enter car\r\n# Y = J\r\nYawLeft = Z\r\n")&&Normalize("Mouse4, E",false)=="Mouse4, E"&&Normalize("Mouse4, E",true)==null&&Normalize("W, bad",false)==null&&Normalize("off",false)=="none";
    }
}
