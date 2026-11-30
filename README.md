# ZKAttendanceCleaner（中控考勤门禁批量管理工具）

把 2018 年的「OIT中控数据清除程序」（zksoftware `UserInfo10` 的换皮 Demo）反编译后重做成的实用版本：
自动发现局域网内的中控考勤机 / 门禁，按离职名单批量删除设备登记数据，支持手动增删改设备、程序内定时和 Windows 计划任务。

- 运行环境：Windows（.NET Framework 4.8，x86）
- 设备通讯：ZKTeco `zkemkeeper` COM 组件（需先注册 SDK，见下文）
- 默认端口：4370

## 功能

| 模块 | 说明 |
|---|---|
| 设备管理 | 自动扫描网段（默认 `192.168.1.0,192.168.50.0,192.168.60.0,172.30.0.0,172.40.0.0`，端口 4370）→ TCP 探测 → zkemkeeper 校验型号/序列号；支持手动新增、修改、删除、启用/停用、连接测试、读取设备人员列表 |
| 数据源 | SQL Server（沿用 `emp` 表 `state='F'`）或 Excel(.xlsx)/CSV 名单；表头含 工号/姓名/卡号 即自动识别 |
| 执行清理 | 按工号（推荐）或卡号匹配设备登记号；先判断设备上是否存在该登记号，再调用 `SSR_DeleteEnrollData`；逐条记录结果与 SDK 错误码；结果自动保存 CSV |
| 定时 | ① 程序内定时（每天 HH:mm，程序需常开）；② 注册 Windows 计划任务（`/silent` 静默执行，可无人值守） |
| 日志 | `logs\zk-yyyyMMdd.log` 按天切分，`logs\result-*.csv` 保存本次删除明细，自动清理 30 天前日志 |
| 升级 | 「升级」页填写 GitHub 升级源（默认 `kaige2019/zk-attendance-cleaner`），检查最新 Release → 比较版本 → 下载 zip 资产 → 自动替换 exe/dll 并重启；私有仓库可填访问令牌 |

## 目录结构

```
ZKAttendanceCleaner/
├─ Program.cs                  入口；支持 /silent 静默模式
├─ MainForm.cs                 全部界面（代码构建，无 designer）
├─ Core/
│  ├─ Models.cs                Device / Staff / ZkUser / 结果模型
│  ├─ DeviceStore.cs           devices.xml 设备持久化
│  ├─ AppSettings.cs           settings.xml 配置 + RSA 加密（兼容原程序密钥容器）
│  ├─ ZkDevice.cs              zkemkeeper 封装（STA 线程调用）
│  ├─ LanScanner.cs            网段展开 + 端口扫描
│  ├─ StaffSource.cs           SQL / Excel / CSV 名单读取
│  ├─ CleanupEngine.cs         删除流程与结果汇总
│  ├─ TaskSchedulerHelper.cs   schtasks 注册/取消
│  └─ Logger.cs                日志
├─ lib/Interop.zkemkeeper.dll  ZKTeco SDK 的 .NET 互操作程序集
└─ ZKAttendanceCleaner.csproj
```

## 编译

```
dotnet build -c Release
```

产物：`bin\Release\net48\ZKAttendanceCleaner.exe`（x86）。

## 部署

1. 目标机安装 .NET Framework 4.8（Win10 1903+/Win11 自带）。
2. 注册中控 SDK：把 `中控最新DLL.rar` 解压出的 `AllSDK` 目录中的 `Register_SDK.bat` 以管理员身份运行（或手工 `regsvr32 zkemkeeper.dll`）。
3. 把 `ZKAttendanceCleaner.exe` + `Interop.zkemkeeper.dll` 放同一目录，首次运行会自动生成 `settings.xml`、`devices.xml`、`logs\`。

## 定时任务

- 程序内定时：勾选「启用程序内定时」并设定时间，程序需保持运行。
- Windows 计划任务：点「注册 Windows 计划任务」，会创建名为 `OIT考勤机离职人员清理` 的任务，每天指定时间调用 `ZKAttendanceCleaner.exe /silent`。可用 `任务计划程序` 查看或改用其它账号运行。

静默模式退出码：`0` 全部成功，`1` 有失败项，`2` 缺配置/名单/设备，`3` 异常。

## 与原程序的关键差异

- 删除对象改为 **工号（emp_id）**，并在删除前校验设备中是否确有该登记号（原程序直接用 `emp_card_no` 卡号，存在删错人的风险）。
- 删除失败不再静默：记录 SDK 错误码并区分「设备无此人 / 删除失败 / 连接失败」。
- 增加二次确认、结果 CSV、日志。
- 支持多设备批量、自动发现、定时执行。
- 配置加密沿用原程序 RSA 密钥容器名 `我是一个大帅哥`，因此原程序 `exe.config` 中的密文在本机可以直接解密迁移；换电脑则需重新填写（RSA 密钥保存在用户配置文件里）。

## 扫描说明

- 支持一次填多个网段，用逗号/分号/空格分隔。
- 写法：`192.168.1.0`、`192.168.1.`（等价的 /24）、`192.168.1.10-60`（只扫一段）、`172.30.0.0`。
- 默认填的是现场 5 个 /24 段：`192.168.1.0`、`192.168.50.0`、`192.168.60.0`、`172.30.0.0`、`172.40.0.0`，共 1270 个地址。
- 分两阶段：先并行 TCP 探测 4370（默认 300ms 超时、64 线程，整轮约 10~20 秒），再对命中的地址用 zkemkeeper 连一次读取型号/序列号。

## 升级

1. 打开「升级」页，升级源默认 `kaige2019/zk-attendance-cleaner`（也可填 `https://github.com/owner/repo`）。
2. 私有仓库需要在「访问令牌」里填一个有 repo 读权限的 PAT（加密保存，仅本机可解）。
3. 点「检查更新」→ 读取 Releases 的最新版本并和本地版本比较；有新版本且带 zip 资产时「立即升级」可用。
4. 点「立即升级」→ 下载到 `%TEMP%\zk-update` → 解压 exe/dll → 生成 `apply-update.bat` → 程序退出，脚本等待 2 秒后替换文件并重启。

发布新版本的做法：在 GitHub 上打 tag（如 `v2.3.0`）并创建 Release，上传含 `ZKAttendanceCleaner.exe` 的 zip 资产，客户端即可在线升级。

## 已知限制

- zkemkeeper 是 32 位 COM 组件，程序必须为 x86。
- `SSR_DeleteEnrollData(enrollNumber, 12)` 中 12 表示删除该用户全部登记数据（指纹/密码/卡），该语义来自 ZKTeco SDK 惯例，建议先在测试机上验证。
- 自动扫描会扫整个 /24 段（254 个地址），可能触发交换机/防火墙告警，可用 `起始-结束` 形式缩小范围（如 `192.168.1.100-160`）。

## 版本

- v2.0.0：反编译重构、设备自动发现、设备增删改、定时清理、日志与 CSV、GitHub 归档。
- v2.1.0：扫描支持多网段（默认现场 5 个 /24 段，共 1270 个地址），自动去重；实测 5 段扫出 9 台开放 4370 的主机。
- v2.2.0：新增「升级」页，升级源填 GitHub 仓库，支持检查 Release、下载资产、自动替换并重启。
- v2.2.1：修正扫描条排版（进度条移到按钮行），窗口加宽到 1120×740。
