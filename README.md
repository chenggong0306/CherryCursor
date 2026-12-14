# 樱桃光标

Windows 10 / 11 本地光标管理器，WPF 与 .NET Framework 4.8。编译和运行均不需要联网。

![樱桃光标主界面](docs/preview.png)

## 主要功能

- 在 6 套内置主题和自定义主题之间切换，预览 Windows 的 17 种指针状态。
- 在试用区体验文字选择、链接悬停和窗口缩放等操作，确认后再应用到 Windows。
- 导入含 PNG 图像的 Mousecape `.cape`、Windows 光标文件夹、ZIP 或 INF 配置，支持 CUR、ANI、PNG、GIF 和 ICO。
- 调整指针大小和点击位置，导出 Windows 光标包，或恢复首次应用前的指针方案。

操作步骤和格式限制见[使用说明](使用说明.txt)。

## 编译

在 Windows 上解压源码，进入包含 Build.ps1 的目录，在 PowerShell 里运行以下命令。

```powershell
.\Build.ps1
```

程序输出到 bin\樱桃光标.exe。默认使用 Windows 目录下 .NET Framework v4.0.30319 的 csc.exe。Builtins.zip、Cherry.ico 和 Logo.png 已准备好，编译时会作为资源嵌入。

## 验证

```powershell
.\Build.ps1 -Test
```

验证程序使用模拟设置和 qa 下独立目录。它会调用 Windows 自带的光标读取功能，检查主题应用和回退过程、导出回读、编辑后重开、按钮事件以及不同尺寸的布局。测试过程不会将主题应用到系统。

## 读代码的顺序

1. App.cs 加载六套主题并打开窗口。Models.cs 里 Theme 是主题，Clip 保存单个指针的画面、各帧时长和点击位置。
2. Main.xaml 与 Styles.xaml 决定布局和样式。Studio.cs 管列表、卡片、动画预览和状态，Actions.cs 负责按钮交互和试用区。SlotEditor.cs 处理替换图案、暂停动画和点击位置微调。
3. Cape.cs 读取 Mousecape 的属性列表，Packs.cs 读取文件夹或压缩包并匹配 Windows 的 17 个角色。Codec.cs 负责图像与 CUR / ANI 文件的转换。UserStore.cs 保存未按应用尺寸缩小的用户主题。
4. Engine.cs 的 Apply、Reset、Restore 只处理当前用户。应用前备份原方案并验证每个文件能被 Windows 加载。异常时尝试回退。测试通过构造参数 sandbox 选择内存存储。

内置素材供本机个人使用，未附带再分发或商业授权。
