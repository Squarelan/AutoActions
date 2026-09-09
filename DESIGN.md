# AutoActions Fluent 设计约定

## 1. 氛围与身份
沿用 WPF / .NET 10 / WPF-UI 4.3.0，参考 Windows 11 设置应用的 Fluent 层级，并非原生 WinUI 3，也不逐像素复制某张截图。保留红色品牌，以 Mica 侧栏、浅层内容画布、细边框设置卡片和克制的红色选中标记形成识别。覆盖主窗口框架、公共控件、添加/编辑动作界面，以及标准 Windows 字体和托盘右键菜单；动作执行、配置格式和即时校验不变。

## 2. 颜色
资源定义位于 `Controls/1_Colors.xaml` 与 `Theming/DarkColors.xaml`；运行时主题继续跟随现有系统设置。颜色只从语义资源读取。

| 角色 / 资源 | 浅色 | 深色 |
| --- | --- | --- |
| WindowBackgroundBrush | #F3F3F3 | #202020 |
| FluentContentBrush | #FAFAFA | #272727 |
| ControlLightBrush / FluentCardBrush | #FFFFFF | #303030 |
| ControlBorderBrush | #D8D8D8 | #484848 |
| FluentCardBorderBrush | #E5E5E5 | #3D3D3D |
| ForegroundBrush | #1F1F1F | #F5F5F5 |
| SubtleForegroundBrush | #616161 | #BDBDBD |
| AccentBrush / PrimaryButtonBackgroundBrush | #C42B39 | #FF8585 |
| ButtonForegroundBrush（主按钮文字） | #FFFFFF | #2B0B0E |
| MouseOverBrush（主按钮悬停） | #B82734 | #FF9B9B |
| PressedBrush（主按钮按下） | #AA2130 | #F27178 |
| FluentButtonHoverBrush | #F3F3F3 | #383838 |
| FluentButtonPressedBrush | #EAEAEA | #292929 |
| DisabledAccentBrush（禁用表面） | #F5F5F5 | #292929 |
| FluentDisabledForegroundBrush | #8A8A8A | #858585 |
| FluentErrorBrush | #B42318 | #FFB4AB |
| FluentErrorBackgroundBrush | #FFF1F0 | #3D2927 |
| NavItemHoverBrush | #0A000000 | #0FFFFFFF |
| NavItemSelectedBrush | #10000000 | #18FFFFFF |

中性色按钮为默认；红色只用于当前导航、输入焦点、主提交按钮。错误必须同时有文字，不能仅以颜色传达。旧状态颜色（ActiveBrush 等）和专用图标颜色继续使用既有语义资源。

## 3. 字体
按微软 Windows Typography / WinUI type ramp 统一排版（https://learn.microsoft.com/windows/apps/design/signature-experiences/typography）。使用本机系统字体，不下载或打包微软字体。
- `WinUIFontFamily`：Segoe UI Variable Text → Segoe UI → Microsoft YaHei UI。正文14 DIP / Regular，行高参考20。
- `WinUIDisplayFontFamily`：Segoe UI Variable Display → Segoe UI → Microsoft YaHei UI。页面标题28 DIP / Semibold；独立分区/弹窗标题20 DIP / Semibold，卡片分组标签14 DIP / Semibold。
- `WinUISmallFontFamily`：Segoe UI Variable Small → Segoe UI → Microsoft YaHei UI。辅助文字12 DIP / Regular，行高参考16。
- `ContentControlThemeFontFamily` 与正文资源指向同一字体，避免原生WPF控件和WPF-UI控件使用不同默认字体。
- 中文由系统中文字体回退提供，不能宣称Segoe UI Variable自身包含全部汉字。常规强调使用Semibold，不使用Bold制造过黑的标题。图标仍用WPF-UI已有Fluent图标字体，不替换成正文字体。
- Windows 10缺少Variable字族时回退到Segoe UI；中文文本允许自然换行，不以固定高度裁剪。
## 4. 间距与布局
4 DIP 为基准：4/8/12/16/20/24/32/48。默认控件最小高度 32，导航项 40，标题栏 48；控件圆角 4，卡片圆角 8。图标 16/20/24 DIP。卡片内边距 16、页面边距 24，弹窗外边距 24×20，组间距 16，字段间距 12。
主窗口默认 1080×720，最低 800×560；左侧导航 200 DIP，内容区自适应。旧页面的复杂表格允许滚动而非挤压、隐藏内容。动作窗口使用可滚动正文与固定底部按钮；按 620×610 和 500×500 两档验证，小尺寸允许纵向滚动，不裁剪提交按钮。

## 5. 复用原语与状态
- `DefaultButton`：中性按钮，支持 default / hover / pressed / disabled / keyboard-focus；保留 Command 和 ContentPresenter，不用文字模板替代真实内容。
- `FluentPrimaryButton`：基于 DefaultButton 的红色主按钮；`FluentSecondaryButton` 为中性别名；`FluentQuietButton` 为低强调辅助操作。
- `DefaultTextBox`、`StyledComboBox`：32 DIP，4 DIP 圆角，中性底色，可见键盘焦点，禁用不出现大块深灰；保留 PART_ContentHost / PART_EditableTextBox 与输入绑定。
- `FluentCardStyle`（Border）、`FluentBodyText`、`FluentCaptionText`、`FluentSectionText`、`FluentTitleText`、`FluentDialogTitleText`：卡片与字体层级。
- 共享尺寸资源：`FluentPagePadding`=24、`FluentCardPadding`=16、`FluentDialogPadding`=24,20、`FluentSectionSpacing`=0,0,0,16、`FluentFieldSpacing`=0,0,0,12、`FluentIconSpacing`=0,0,12,0、`FluentControlHeight`=32、`FluentCardCornerRadius`=8、`FluentControlCornerRadius`=4。
- `FluentWindowStyle`：主窗口与弹窗共享 48 DIP WPF-UI TitleBar + 原生 WindowChrome，内容保留 AdornerDecorator，关闭沿用既有 Window.Closing 行为。主窗口内容视口最低 560×380，超出时显示滚动条；既有双栏设置页最低宽度 880，以保留快捷动作卡片完整可达性。
- 主窗口导航沿用 TabControl，不引入路由/状态框架；具有选中标记、hover、可见焦点和 AutomationProperties.Name。
- 动作编辑器沿用 `ActionType` 名称与 `ContentControlViewModel`、`CanCreate`、`CannotSaveMessage` 绑定。底部主按钮 `IsDefault=true`，关闭按钮 `IsCancel=true`（Esc 关闭，不暗示回滚已存在的编辑即生效行为）。保留每次输入更新的 ResolutionText/RefreshRateText 草稿，不回退到 LostFocus 或数值转换器。
- 显示器设置以设备、HDR、分辨率、刷新率、色深分组；字段保留启用开关、明确单位/格式提示，不新增硬件操作。

- 托盘菜单：基于现有WPF-UI `UiContextMenu` / `UiMenuItem`，使用库自带的圆角、阴影、子菜单、选中/禁用与键盘行为；正文14、主菜单宽132–210 DIP（中文默认132 DIP）、子菜单160–360 DIP、父子表面间距4 DIP、项目最小高32、Fluent图标16。移除自制92%透明层，不假称真实Acrylic。每次右键前仍重建当前应用和动作列表；不修改动作执行逻辑。

## 6. 层级与效果
Windows 11 上沿用 DWM Mica，Windows 10/不支持时使用主题实色回退。侧栏/标题栏允许系统背景透出，内容区与卡片通过色阶和 1 DIP 边框分层。无渐变宣传背景、无装饰动画、无阴影堆叠。关闭、拖动、缩放和任务栏交互必须保留。

## 7. 交互与可访问性
首要用户：中文 Windows 桌面用户、键盘用户、高 DPI/较小窗口用户。焦点可见，Tab 顺序随视觉顺序，保留系统高 DPI 布局；错误紧邻表单且自动更新，不抢焦点。中文/长显示器名称换行或提供完整 ToolTip。窗口和标题栏保留克制且可打断的状态反馈，反馈时长120ms，窗口最小化/最大化/还原的过渡交给系统控制；尊重系统关闭动画设置，不用逐帧定时器操纵窗口位置/大小，不增加装饰动画。

## 8. 验收与边界
通过真实 WPF 控件的隔离状态夹具验证浅/深主题、默认/禁用/焦点、合法/非法输入、动作切换、编辑模式、紧凑尺寸与中文文本。禁止从测试启动真实 AutoActions.App 或运行用户动作；使用替身设备与无动作的配置副本。WPF 原生应用不适用浏览器 Lighthouse/375px 页面指标，使用桌面尺寸与 100/150% DPI 的原生渲染证据。截图不代表 HDR/Mica 的实际系统合成或屏幕阅读器认证，需明确说明未覆盖项目。
样式编号源文件修改后调用 `scripts/merge_xaml_resources.ps1` 重新合并 `AppResources.xaml`；不得把输出文件作为输入再次合并。回归后生成发布包，检查 WindowsBase 10.0 身份；真实启动须另行验证，不能以布局检查代替。若另行开展本地部署，须先备份自选安装目录，保留 UserSettings.json 和日志。本地验证产物不随源码发布。尚未完成的其他内容页重排属于下一轮，不能声称全应用已重设计。

## 9. 升级器窗口
复用同一WPF/WPF-UI方案，不引入WinUI3。升级器与主程序共享链接的Controls/AppResources.xaml、DarkColors.xaml、Logo.ico及现有Mica辅助器；不复制一套颜色/字体定义。
- 窗口基准620×460，最小520×360；既有WinUIFontFamily正文14、标题28/20、卡片/按钮/错误资源继续适用。
- 清楚显示当前阶段：准备、下载/读取包、解压、等待程序退出、备份、替换文件、清理旧文件、重新启动、清理临时文件；进度值来自真实字节/文件计数，未知总量用不确定进度，不虚构整体百分比。
- 窗口展示安装位置、当前状态、进度、可复制的错误详情。无参数直接打开时仅提示从AutoActions发起升级，不自行选择/修改安装目录。
- 更新在后台线程执行，UI线程仅接收进度。忙碌时关闭按钮及关闭事件不能中断写入；失败后可关闭并查看详情，成功自动退出升级窗口。
- 保留既有四/五参数协议与退出码。另支持显式--headless入口供命令行和自动化使用；无参数或图形入口失败不得偷偷运行升级。
- 更新、清理和重启结果分别表达，不把“文件已更新但重启失败”说成“已回滚”。首次 1.10.2 升级仍使用其旧升级器，新窗口不追溯替换已经启动的旧进程，也不为首升补上新事务回滚；升级前须独立备份。
- 实测只使用自有临时安装目录和无害重启夹具，禁止启动真实主程序或切换设备。共享自包含运行时仍保持WindowsBase 10.0合并保护。

## 10. 窗口与菜单修补
- 托盘仍复用WPF-UI真实模板，但取消会让子Popup锚点失效的90 DIP平移，使用120ms淡入；关闭系统动画时立即显示。子菜单以父行全宽为锚点，扣除模板阴影边距，右侧优先、屏幕边缘可向左展开，始终保持4 DIP间距。长中文项目单行省略并保留完整ToolTip。
- 主窗口记住正常还原位置/尺寸和最大化状态；不保存最小化坐标；断开显示器后回到可见工作区。继续关闭到托盘，不因动画或恢复位置运行用户动作。

- 标题栏保留WS_CAPTION和WindowChrome，原生DWM处理窗口过渡；悬停颜色与按压透明度反馈120ms，按压opacity0.72，取消/隐藏/失活恢复正常。没有伪造固定窗口过渡时间或操作系统动画效果。机制参考beui button的即时状态反馈和reduced-motion分支，按WPF原生非客户区输入适配，不引入React或动画依赖。
