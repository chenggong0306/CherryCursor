# 🍒 樱桃光标 · CherryCursor

把 Mac 上的 **Mousecape 主题带到 Windows**，也可以用一张 **GIF 做动态鼠标指针**。先在文字、链接和窗口边缘试试手感，满意后再应用到桌面。

**[下载 Windows 免安装版](https://github.com/chenggong0306/CherryCursor/releases/latest/download/CherryCursor-Windows.zip)**　·　**[在线试用 7 套主题](https://chenggong0306.github.io/CherryCursor/)**　·　[版本说明与校验值](https://github.com/chenggong0306/CherryCursor/releases/latest)　·　[English](README.en.md)

[![Windows 构建与测试](https://github.com/chenggong0306/CherryCursor/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/chenggong0306/CherryCursor/actions/workflows/windows.yml)

**1.1.2 高清版** 为高分屏和外接显示器改进了指针缩放。比如你选了 48 px，只要原图够大，新版就会从原图直接生成 60 px、72 px 等尺寸的静态指针，供 Windows 在不同缩放比例下选用。动态指针也支持多档尺寸，具体档位取决于原图和动画大小。

**从旧版升级，请重新点一次「应用主题」。** 先退出旧版，把新版解压到新文件夹，打开后选回原主题，保持原来的大小再应用。只打开新版，Windows 还会继续用旧的指针文件。

[![樱桃光标中的大笨狗，点击在线试用 17 种指针](docs/preview.png)](https://chenggong0306.github.io/CherryCursor/?theme=dog#preview)

**选一套在线试试**　[大笨狗](https://chenggong0306.github.io/CherryCursor/?theme=dog#preview) · [樱桃小丸子](https://chenggong0306.github.io/CherryCursor/?theme=maruko#preview) · [奶茶鼠](https://chenggong0306.github.io/CherryCursor/?theme=milk#preview) · [轻松熊](https://chenggong0306.github.io/CherryCursor/?theme=bear#preview) · [米菲](https://chenggong0306.github.io/CherryCursor/?theme=miffy#preview) · [飞天小女警](https://chenggong0306.github.io/CherryCursor/?theme=girls#preview) · [奶蛙](https://chenggong0306.github.io/CherryCursor/?theme=naiwa#preview)

## 第一次换光标

1. 解压 **CherryCursor-Windows.zip**，双击 `樱桃光标.exe`。打开程序不会修改系统指针。下载页里的 Source code 是给自行编译的人用的。
2. 选「樱桃小丸子」，点 **试用指针**。从空白处移到文字，再移到链接，看小丸子从眨眼变成戴眼镜、冒爱心。想让鼠标停着也会动，试试「奶茶鼠 2.0」或「轻松熊」。
3. 把大小调到顺手的 **32–128 px**，点 **应用主题**。关掉软件仍然生效。想换回来，重新打开程序点 **恢复原光标**。

适用于 Windows 10 / 11 和 .NET Framework 4.8，简体中文界面，可离线使用。程序未签名，下载后可[核对 SHA-256](https://github.com/chenggong0306/CherryCursor/releases/latest) 或自行编译。

## 用自己的图案

| 你手里的素材 | 怎么用 |
| --- | --- |
| Mac 上的 Mousecape 主题 | 拖入含 PNG 图案的 `.cape` 文件。支持 XML 和二进制格式，暂不支持纯 HEIC 包。 |
| GIF、PNG、ICO、CUR 或 ANI | 点开要替换的那格，拖入文件，把红色十字移到箭头尖或指尖。动画每个指针最多 128 帧。 |
| Windows 光标包 | 拖入文件夹、ZIP 或带有配套光标的 `Install.inf`。只读取 INF 配置，导入时不会运行安装命令。 |

Windows 有 17 种指针状态。主题没有覆盖的位置会用 Windows 默认指针。编辑内置主题会创建副本，点 **导出** 可带着整套 ZIP 去另一台电脑使用。

| 深色背景下试用奶茶鼠 | 放大调整点击位置 |
| --- | --- |
| [![深色预览](docs/milk-night.png)](docs/milk-night.png) | [![图案编辑器](docs/editor.png)](docs/editor.png) |

## 想换回来，或遇到问题

- **恢复原光标** 会找回首次应用前的方案和大小。**Windows 默认** 会切到系统默认，仍保留备份。移除软件前请先恢复并导出要保留的主题，再清理 `%LOCALAPPDATA%\CherryCursor`。
- 网页试用只展示静态帧。远程桌面、部分游戏和网页可能自己绘制光标，建议先在本机的「试用指针」窗口对比。
- 查看[完整使用说明](使用说明.txt)和[主题来源与署名](CREDITS.md)。如果它帮你用上了喜欢的光标，欢迎点 **Star** 收藏。遇到导入失败，请[反馈文件格式、Windows 版本和出问题的指针状态](https://github.com/chenggong0306/CherryCursor/issues/new/choose)。

<details>
<summary>开发者指南 · 编译、测试与代码结构</summary>

## 编译

在 Windows 上解压源码，进入包含 Build.ps1 的目录，在 PowerShell 里运行以下命令。

```powershell
.\Build.ps1
```

程序使用 C#、WPF 和 .NET Framework 4.8，输出到 `bin\樱桃光标.exe`。默认使用 Windows 目录下 .NET Framework v4.0.30319 的 csc.exe。Builtins.zip、Cherry.ico 和 Logo.png 已准备好，编译时会作为资源嵌入。

### 随主题打包

运行 `.\Build.ps1 -ThemeOnly` 会生成 `bin\theme-only\樱桃光标.exe`，其中不含内置主题。将导出的主题 ZIP 解压，把这个 EXE 放到 `scheme.json` 和 `Cursors` 文件夹旁，再将这三项一起压缩。买家全部解压后双击 EXE 即可预览该主题，点「应用主题」才会更改系统指针。

## 验证

```powershell
.\Build.ps1 -Test
```

验证程序使用模拟设置和 qa 下独立目录。它会检查多尺寸指针的点击位置、动画时长、旧版升级提示和随包主题，并调用 Windows 自带的光标读取功能，测试主题应用和回退、导出回读、编辑后重开、按钮事件以及不同尺寸的布局。测试过程不会将主题应用到系统。

## 读代码的顺序

1. App.cs 加载内置主题并打开窗口。Models.cs 里 Theme 是主题，Clip 保存单个指针的画面、各帧时长和点击位置。
2. Main.xaml 与 Styles.xaml 决定布局和样式。Studio.cs 管列表、卡片、动画预览和状态，Actions.cs 负责按钮交互和试用区。SlotEditor.cs 处理替换图案、暂停动画和点击位置微调。
3. Cape.cs 读取 Mousecape 的属性列表，Packs.cs 读取文件夹或压缩包并匹配 Windows 的 17 个角色。Codec.cs 负责图像与 CUR / ANI 文件的转换。UserStore.cs 保存未按应用尺寸缩小的用户主题。
4. Engine.cs 的 Apply、Reset、Restore 只处理当前用户。应用前备份原方案并验证每个文件能被 Windows 加载。异常时尝试回退。测试通过构造参数 sandbox 选择内存存储。

</details>

内置素材供个人体验，角色及图案的权利归各自权利人所有，未附带再分发或商业授权。
