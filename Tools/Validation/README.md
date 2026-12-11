# 双打球路分析器

## 取位与回球判断（2026-12-09）

每拍先看来球预演，再在暂停状态下取位，确认后球飞到你实际能碰到的点，然后选球种（非发球再选线路），得到「取位」和「回球」两条判断。九宫格不显示，只在请求提示或给出结论时高亮本球的最佳区域。方案见 `Docs/InterceptZonePlan.md`，依据见 `Docs/CoachingSources.md`。

当前验证入口有两个，都不能在用户正在编辑的原项目运行。

- **模型校验** `InterceptModelChecks.cs`：不启动 Unity。在 `Logs/InterceptValidation/ModelChecks.csproj` 中用 Unity 自带的 .NET 编译五个模型文件和两个校验文件，引用 `UnityEngine.CoreModule.dll`。`figures` 参数输出方案书示例的数字，`geometry` 参数运行旧的 `AnalysisGeometryChecks` 作为回归。

  ```text
  "<Unity>/Editor/Data/DotNetSdk/dotnet.exe" build -v q -nologo
  <同一 dotnet> bin/Debug/net8.0/ModelChecks.dll [figures|geometry]
  ```

  2026-12-09 实测：`INTERCEPT MODEL PASSED: 1286 checks`，4 个有来球的开局、108 条返回分支；回归 `ANALYSIS GEOMETRY PASSED: 61900 checks`。

- **流程冒烟** `InterceptSmoke.cs`：需要隔离工程 `Temp/InterceptValidationProject`。`Temp` 被清空后按下面的清单重建，再把本文件复制到该工程的 `Assets/Editor`。

  ```text
  -batchmode -projectPath "D:\badminton game\Temp\InterceptValidationProject" -executeMethod InterceptSmoke.Run -logFile "D:\badminton game\Logs\InterceptValidation\UnityIntercept.log"
  ```

  隔离工程内容：原场景 `Assets/Scenes/SampleScene.unity`、球场 FBX、`Resources`（人物模型）、`Settings`、`Shaders/BadmintonGlow.shader`、`Tactical` 脚本及其 `.meta`、`ProjectSettings`、`UserSettings`。`Packages/manifest.json` 只保留 Input System、URP 及其依赖，包用 `file:` 指向原项目 `Library/PackageCache` 中的同名目录，离线即可解析；内置模块按原版本号声明。

  冒烟覆盖：预演结束后进入取位；球停在无人接的落点；球盘只在己方半场取点；提示显示最佳区域；偏离球路的站位被拒绝并说明原因；暂停时不能移动和确认；参考脚位确认后重放到实际击球点，情境按实际触球点重建；每种球种先得到判断再出球，排序与模型一致；判断卡上重新取位恢复原来的来球；重置回到预演；五情境乘三对手共 39 条出球分支走完取位、回球、回位、结果；下一拍先飞来球、从玩家选的回位位置开始取位；动作示意关闭后回到球种选择；800×600 下的判断卡。外观检查：来球和出球途中的拖尾出现、球停止后拖尾消失；取位阶段落点光环出现、出球时没有；出球时的击球波纹；搭档人物存在并朝向对手；场景文字在训练中隐藏；两只鞋跟随脚步姿态。

  2026-12-09 实测：`INTERCEPT VALIDATION checks=206 branches=39 runtimeErrors=0 editorSearchErrors=0`，日志 `Logs/InterceptValidation/UnityIntercept.log`。8 张截图（`08-trail-incoming`、`10-intercept` 至 `15-narrow-verdict`、`16-trail-outgoing`），已查看拖尾、落点光环、搭档人物以及原有的取位面板、提示按钮、判断卡配色和小窗口排版。拖尾是否顺滑、发光是否刺眼，需要玩家在原项目运行窗口里实际观看确认，批处理截图不能代替。

  截图不含鼠标悬停和按下反馈，也不能代替真实 Game 窗口中的点击手感。取位点击、方向键微调和三个判断卡按钮，需要玩家在原项目实际操作确认。39 条分支中有 0 条被回球评估拒绝。检查数量不代表判断标准已经过教练校准。

下文的 `SequenceSmoke.cs` 记录的是加入取位阶段之前的界面，其中「来球结束后直接进入球种问题」「确认一次回位」等断言不再适用于当前流程，不应再作为回归入口。

## 逐步选择界面（2026-11-16）

当前界面改为固定二维俯视球盘与单一步骤卡片。进入时先显示欢迎页（"来练球吧！"与昵称输入，昵称存于 PlayerPrefs，空昵称称"球友"），确认后欢迎页淡出、右侧面板滑入。准备按情境、对手依次选择；一拍按球种、线路、自己回位、搭档回位、结果依次推进。发球跳过线路问题。回位可点击己方二维球盘，确认后应用；左侧维持球员眼高的广角视野。

本次验证入口为 `SequenceSmoke.cs`，只复制到独立 `Temp/SequenceValidationProject/Assets/Editor` 后执行 `-executeMethod SequenceSmoke.Run`。使用原场景与项目渲染设置的副本。`Logs/SequenceValidation/UnityFinal.log` 记录 138 项检查通过，运行错误为 0，另记录 1 次既有编辑器 SearchDatabase 启动索引异常。截图覆盖 1280×720 与 800×600，含 IMGUI 侧栏，已查看球种、线路、回位和结果排版。

下文的 AnalyzerSmoke 记录是旧流程验证；其单次 ConfirmRecovery 假设不适用于当前自己、搭档两次确认流程，不能作为当前界面回归入口。
## 历史流程（2026-10-13）

选择经典情境与对手偏好，观察第一视角来球，比较直线、斜线或中路回球，再规划回位并分析对手的一条可能回复。

- 情境：变线与下一拍、发短球后的网前分工、接杀后的防守转进攻、跟进与轮转、搭档失位后的补位。
- 对手：偏爱杀球、网前施压、吊球；偏好只对当前候选回球加权，不读取玩家的回位坐标来故意挑最难的一球。
- 确认回位后不再测试键盘反应或判定是否进入小圈；输出“主动处理 / 处理受限 / 到位困难（估计）”。困难不等于现实中接不到。
- “换一种球路对比”恢复当前拍的四人位置和随机种子；“调整回位”保留本拍回球；“按示例触球继续”明确假设在示例位置接到球，再建立下一拍。
- 动作示意包含准备、到位、触球、回动；可暂停和拖动查看，退出后恢复原第一视角与进度。它不是经教练校准的动作教学。

默认教学只有一句后果和一句策略。覆盖参考圆半径 0.8 米仅作显示，接球动作范围为模型假设，不是合格区域或真实人体极限。模型及来源边界见 `Docs/CoachingSources.md`。

## 当前验证入口

`AnalyzerSmoke.cs` 与 `AnalysisGeometryChecks.cs` 是当前验证；下方列出的旧验证器只记录历史流程，不应编译进当前隔离测试项目。

将 Tactical 脚本、球场 FBX 与这两个验证文件复制到独立的 `Temp/AnalysisValidationProject`，验证文件放在其 `Assets/Editor`；引用本机缓存的 Input System。不要在用户正在编辑的原项目运行入口。

```text
-batchmode -projectPath "D:\badminton game\Temp\AnalysisValidationProject" -executeMethod AnalyzerSmoke.Run -logFile "D:\badminton game\Logs\AnalysisValidation\UnityAnalyzer.log"
```

验证遍历五情境、三方向、三对手与可行回球，检查过网及触球连续性、多个可处理位置、困难但不失败、同拍对比、接续后的对比、发球选项安全、暂停、动作示意和相机恢复。检查数量与结果以当次 `ANALYZER VALIDATION` 日志为准，不等于教练认证。

截图为 1280×720 与 800×600 的相机画面，含非空像素检查，不含 IMGUI 侧栏。实际 Game 窗口按钮排版和原项目 URP 材质仍须体验确认。只有特定的 Unity SearchDatabase 启动索引异常单独计数，其余运行错误使验证失败。

2026-10-13 最终实测：`Logs/AnalysisValidation/UnityAnalyzerFinal.log` 记录 70,145 项检查通过，117 组开局分析，其中 38 组到位困难但正常进入分析；4 张相机截图通过像素检查，运行错误为 0，另记录 1 次编辑器 SearchDatabase 启动索引异常。短发球触球时双脚位于短发球线后，关闭动作示意后隐藏模型并恢复分析状态的回归也通过。运行时代码另行编译通过，无警告。

## 历史记录：连续接球原型（已替换）

以下内容仅描述 2026-10-12 的旧流程，不代表当前分析器的判定方式。

练习流程：看来球 → 在击球点观察全场并选择回球 → 出球时回动 → 确认站位 → 观察并移动接对方回球 → 从实际接触点选择下一拍。未能及时到位时，这次回合结束，可以重试同一拍的回动。

相机始终处于球员眼睛高度。判断阶段扩大视野并朝向球网；右键拖动环顾，F 看球，Tab 看场，暂停时也可以转头。出球、对手回球时可以移动，W/S 朝网前/底线，A/D 朝左/右，Shift 细调。Enter 确认站位，Space 暂停，R 重置当前开局，N 换开局。

参考位置是具体坐标，以半径 0.15 米的小圆标示；它是对本关预设回球路线、移动速度、反应延迟和搭档职责计算出的建议，不是真实双打的唯一正确落脚点。对方回球路线在确认位置后显示；距离、用时和剩余时间来自同一模型。教学正文为一句后果预测和一句策略指示。知识来源、原文支持范围与游戏参数的区别见项目知识来源说明。

## 隔离验证

当前 Unity 验证入口是 `ContinuousRallySmoke.cs`。`FirstPersonSmoke.cs` 和 `RecoverySmoke.cs` 是旧流程历史记录，不应编译进当前测试项目。模型层的几何与策略检查另见模型验证器。

将 Tactical 脚本、场景设置菜单和球场 FBX 复制到一个隔离项目，再将 `ContinuousRallySmoke.cs` 放到该项目的 `Assets/Editor`。包引用使用本机缓存，确认旧验证入口已经移出该项目的 Assets。只在隔离项目执行：

    -batchmode -projectPath "隔离项目的绝对路径" -executeMethod ContinuousRallySmoke.Run -logFile "D:\badminton game\Logs\RallyValidation\UnitySmoke.log"

入口会新建验证场景，进入 Play 模式并在完成后退出。不能对用户正在编辑的原项目执行此入口。

运行验证覆盖九种开局选择，每种至少连续接回三拍；玩家通过实际移动方法以 0.02 秒步长前进，遵守反应延迟和实际回球时长，不通过写入玩家位置使测试成功。还检查精确参考点、场地边界、过大输入限幅、下一拍四人位置延续、真实到不了的失败路径、同一拍重试、原开局重置、暂停环顾、F/Tab、判断视野、相机眼高和禁用后恢复。

检查数量、成功接回次数和是否通过以当次日志中的 `CONTINUOUS RALLY VALIDATION` 为准。未实际完成运行不能报告通过。运行看门狗在 85 秒触发失败；不包含 Unity 启动、包导入和编译。

有图形设备时会导出判断阶段与对方回球阶段的相机截图。该截图不含 IMGUI 侧栏；后台模拟不能代替真实 Game 窗口的鼠标点击、中文排版和原项目 URP 画面验收。

Unity 6000.5 全新批处理项目的已知 SearchDatabase 启动索引异常被精确识别并单独计数；其他错误仍导致验证失败，不会被忽略。

## 本次验证记录（2026-10-12）

当前脚本编译通过。隔离 Unity 运行日志 `Logs/RallyValidation/UnityContinuousFinal.log` 记录 10,017 项断言通过、27 次定时接回、训练运行错误为 0；另单独记录 1 次已知编辑器搜索索引异常。
模型的独立几何遍历检查通过 30,303 项断言。检查数量不代表策略已经通过教练验证。
已查看暂停判断和对手回球的相机截图；真实 Game 窗口按钮排版及原项目 URP 材质尚需实际体验确认。
界面的 0.1 米按钮仅在暂停规划阶段可用；定时接球依靠键盘移动，避免按钮叠加额外移动速度。

