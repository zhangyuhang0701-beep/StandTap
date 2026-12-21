# 指替 / StandTap

指替 / StandTap 是一个重复操作工具：按用户设好的位置重复点击或滑动，用来代替手指频繁重复操作界面。

## 仓库内容

| 目录 | 内容 |
|----|----|
| `android/` | 安卓应用源码（包名 `app.standtap`，版本 0.1.0，最低支持 Android 8.0 / API 26） |
| `prototype/` | 浏览器原型：`click-mode.html`（引用 `swipe-workspace.js`），用浏览器直接打开即可查看 |
| `windows/` | Windows 版源码。Windows 版在源码、程序信息和资源文件里的名字是 **TapChain**（版本 0.1.0-preview） |
| `branding/` | 应用图标原图 |
| `PRODUCT.md`、`ARCHITECTURE.md` | 产品说明与技术架构说明 |

## 安卓应用

- 首页有“点击”和“滑动”两个入口。点击模式在屏幕上放置圆点，可设置点击间隔、延时、总次数，并可添加联动点击；滑动模式在方框内录制一次滑动，再按设定重复回放。
- 同一时间只运行一种模式。运行期间，通知栏提供暂停、关闭和红色的紧急停止。
- 设置里可以选择语言（跟随系统、简体中文、English），以及是否在首页显示操作说明。

### 权限与无障碍

- 安卓版需要开启“指替”的**无障碍服务**，才能在其他应用上显示圆点和滑动方框，并执行点击或滑动。圆点和方框由无障碍服务绘制，不另外申请“显示在其他应用上层”。
- **点击模式**会在放置圆点时，通过无障碍读取该位置的可点击控件并绑定为点击目标；开始前再确认仍是同一个控件，然后触发该控件的点击。如果目标没有绑定、找不到、匹配到多个、已不可点击、页面变化或被拒绝，点击会暂停并提示原因，不会改用坐标手势模拟。
- **滑动模式**通过无障碍服务的手势功能回放录制的滑动。
- 紧急停止放在通知里，因此还需要**通知权限**。
- 首次打开或权限不足时，应用会先说明用途，再由用户选择是否前往系统设置开启；应用不会替用户开启权限。

## 构建

### 安卓

需要 JDK 17 和 Android SDK（`compileSdk = 37`）。工程使用 Gradle Wrapper（Gradle 9.9.2，Android Gradle 插件 9.5.3）。

在 `android/` 目录下执行：

```
# Windows
gradlew.bat assembleDebug

# macOS / Linux
./gradlew assembleDebug
```

调试包输出在 `android/app/build/outputs/apk/debug/`。运行单元测试：`gradlew.bat testDebugUnitTest`（或 `./gradlew testDebugUnitTest`）。

本机 SDK 路径写在 `android/local.properties`，该文件不纳入版本库。

### Windows（TapChain）

构建脚本是 `windows/scripts/build.sh`，使用 Windows 自带的 .NET Framework 4.x C# 编译器（`csc.exe`），需要在带 bash 的环境（如 Git Bash）中运行：

```
bash windows/scripts/build.sh
```

默认输出到 `windows/build/out-win-x64/`，也可以把输出目录作为参数传入。目标系统为 Windows 10 / 11 x64。

### 浏览器原型

直接用浏览器打开 `prototype/click-mode.html`。

## 已知限制

- 安卓点击模式依赖圆点下方存在可点击控件；控件不支持点击、页面变化或目标无法确认时会暂停，不会改用坐标点击。
- 部分安卓厂商系统会限制无障碍服务，可能需要在系统设置中允许“受限制的设置”、调整电池策略或允许自启动。
- Windows 版点击模式通过 UI Automation 在后台触发绑定的控件；控件不支持时会停止并提示，不会改用鼠标模拟。
- Windows 版滑动模式通过模拟鼠标输入回放，运行期间会移动系统鼠标光标。
- Windows 版以普通用户权限运行；以管理员权限运行的窗口、UAC 安全桌面和部分全屏游戏可能无法接收模拟输入。
- 请只在自己的设备、自己的任务上使用，并遵守所操作应用和平台的规则。

## 许可证

本项目采用 GNU 通用公共许可证第 3 版（GPL-3.0）。全文见 [LICENSE](LICENSE)。