# Sedentary Reminder for Windows

一个只依赖 Windows 自带组件的久坐提醒工具。

## 功能

- 单文件 `exe`，双击即可运行
- 图形界面完成全部配置
- 连续工作超过设定时长后弹出置顶提醒
- 空闲达到休息阈值后自动重置连续工作计时
- 支持重复提醒、最小化到托盘、开机自启
- 设置保存到当前用户注册表，不依赖外部配置文件

## 工作判断方式

程序通过 Windows 的 `GetLastInputInfo` 判断用户是否仍在操作电脑：

- 鼠标移动、点击
- 键盘按键

只要最近一段时间有输入，就继续计入“连续工作时间”；如果达到“休息判定时长”都没有输入，则视为已经休息。

## 仓库结构

- `src/Program.cs`：完整源码
- `build.bat`：一键编译脚本
- `LICENSE`：MIT 许可证

## 本地编译

在 Windows 上双击 `build.bat`，或在命令行运行：

```bat
build.bat
```

编译产物输出到：

```text
dist\SedentaryReminder.exe
```

## 使用说明

1. 双击 `久坐提醒.exe`
2. 在界面中设置提醒时长、休息阈值、重复提醒间隔
3. 点击“开始提醒”
4. 关闭窗口时程序会最小化到托盘
5. 如需彻底退出，使用托盘菜单“退出程序”

## 开源说明

- 默认采用 MIT License
- 欢迎 Fork、Issue、Pull Request
