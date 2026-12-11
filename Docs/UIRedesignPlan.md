# 界面改版方案

撰写日期：2026-12-11。状态：第一期（2.1–2.6）与第二期（3.1、3.2）已实施并逐项提交；第三期 uGUI 迁移未开始。实施与方案有两处出入：收起面板的快捷键用反引号（`）而非 Tab（Tab 已被「观察球场」占用）；3.2 的回合小结做成 Feedback 面板内的时间线徽章行，而不是弹窗，「再来一回合 / 换个情境」沿用现有按钮。本方案只改界面与交互，不改教学逻辑、判定参数和弹道模型；`Docs/CoachingSources.md` 中的规则 ID 对应关系不受影响。

参考来源：[Aim Lab 任务卡片](https://win.gg/news/kovaak-2-0-vs-aim-lab-which-is-the-best-aim-trainer/)、[Coach Board 战术板](https://www.coachboard.app/)、[KlipDraw 聚光灯](https://www.analysispro.com/klipdraw)、Chess.com Game Review 徽章、NBA 2K 分级颜色反馈、Duolingo 课程路径、[diegetic HUD 原则](https://www.cubix.co/blog/diegetic-vs-non-diegetic-hud-in-game-ui/)。

## 0. 现状

界面全部由 IMGUI（`OnGUI`）绘制，集中在三个文件：

| 屏幕/元素 | 位置 | 现状 |
| --- | --- | --- |
| 欢迎页 | `TacticalShotTrainer.Welcome.cs` | 昵称输入 + 开始按钮，动画完整，保留 |
| 选情境 | `TacticalShotTrainer.UI.cs` `DrawAnalysisControls` `configurationStep == 0/1` | 侧栏里的五个文字按钮，无预览、无进度 |
| 侧栏面板 | `TacticalShotTrainer.UI.cs` `OnGUI` | 步骤条 + 球盘 + 滚动区，信息密度高 |
| 判定反馈 | `VerdictLine` + `Stage.Verdict`/`Stage.Feedback` | 彩色文字行，没有一眼可读的徽章 |
| 二维球盘 | `DrawMiniMap`/`MapDot`/`MapFlight` | 圆点 + 静态线路，演示时无主次之分 |
| 即时反馈 | 无 | 判定只在侧栏出现，第一视角下不抬头看侧栏就看不到 |

## 1. 改版目标

1. 每个屏幕只服务一个任务（KovaaK 重设计案例的教训：密集列表改卡片）。
2. 判定结果一眼可读：颜色徽章先于文字（Chess.com / NBA 2K 思路）。
3. 演示时视线被引导：聚光灯压暗无关元素、轨迹链式出现（KlipDraw 思路）。
4. 第一视角下屏幕尽量少覆盖层，信息留在 3D 世界（沿用 `Docs/VisualPolishPlan.md` 的落点光环/地面投影方向）。
5. 训练内容有组织感：情境做成有进度、可解锁的路径（Duolingo 思路，轻量化）。

## 2. 第一期：快速见效（保留 IMGUI，只改绘制）

预计 1–2 个工作日，每项独立可验收。

### 2.1 徽章化判定（对应 Chess.com / NBA 2K）

- 新增 `DrawBadge(Rect, string text, BadgeLevel level)`：圆角胶囊背景 + 短标签，三级配色沿用现有绿/琥珀/灰（`VerdictLine` 里 `good/acceptable` 两套色），困难用灰而不是红——与 `Docs/CoachingSources.md`「到位困难不等于接不到」的措辞边界一致。
- `Stage.Verdict` 的两条 `VerdictLine` 改成「徽章 + 标题 + 细节」三段式：徽章显示「到位 / 可接 / 困难」和「可行 / 受限」，标题和细节保持现有文案。
- `Stage.Feedback` 顶部同样放 `AnalysisReport.Label` 对应徽章，后果句、策略句保持现有两行结构（文档的「两句反馈」规则不变）。
- 改动点：`TacticalShotTrainer.UI.cs` 新增 `DrawBadge`，改 `VerdictLine` 和 `DrawAnalysisControls` 的 `Verdict`/`Feedback` 分支。

### 2.2 选情境卡片化（对应 Aim Lab 任务卡片）

- `configurationStep == 0` 从侧栏五个文字按钮改成**全屏卡片网格**：5 张卡，2–3 列自适应，每张卡含：情境名、一句话说明、缩略球场示意图、完成标记。
- 缩略图直接复用 `DrawMiniMap` 的绘制函数（加参数 `interactive=false`、指定绘制该情境开局阵型），不需要额外美术资源。
- 完成标记：`PlayerPrefs` 记录每个情境完成过几拍（`TacticalTrainer.Lesson.{name}.Shots`），卡片右上角显示「已完成 n 拍」或对勾。
- 对手偏好（`configurationStep == 1`）保持侧栏三步流程，不改。
- 改动点：`TacticalShotTrainer.UI.cs` 的 `configurationStep == 0` 分支抽出为 `DrawLessonCards()`；`DrawMiniMap` 加预览模式参数；`TacticalShotTrainer.cs` 完成一拍时写 PlayerPrefs。

### 2.3 球盘聚光灯（对应 KlipDraw Spotlight）

- 新增 `MapSpotlight(Rect court, params Vector3[] involved)`：在球场范围内画半透明深色罩，再用完整透明度重画涉及的球员 token、球和当前线路。
- 各阶段涉及集：`Incoming` = 你 + 球路；`ShotChoice` = 你 + 搭档；`OpponentReturn` = 对手 A/B + 回球线路。取位阶段不压暗（要看全局）。
- 改动点：`DrawMiniMap` 内按 `CurrentStage` 组装涉及集，先画全量再罩暗再重画涉及项；`MapDot` 加 alpha 参数。

### 2.4 轨迹链式动画（对应 KlipDraw 链式箭头）

- `MapFlight` 和 `Response`/`SelectedReturn` 的线路改为按时间比例渐进画出：新增 `MapAnimatedLine(court, from, to, color, reveal)`，`reveal` 从线路出现时刻起 0.4 秒从 0 到 1，用现有 `EaseOutBezier`。
- 多条线路依次延迟 0.12 秒出现（链式），引导视线顺序。
- 受 `reduceButtonMotion` 开关控制，开启时直接全量绘制。
- 改动点：`MapFlight`、`DrawMiniMap` 线路调用处。

### 2.5 即时反馈 toast（对应 FIFA / NBA 2K 大字反馈）

- 进入 `Stage.Verdict` 和 `Stage.Feedback` 的瞬间，屏幕中上部弹一个 toast：徽章 + 一句话（取位或回球结论），2 秒后渐隐。第一视角用户不用转头看侧栏。
- 数据结构：新增 `toastText/toastLevel/toastShownAt` 字段，进入相关 Stage 时填充；`OnGUI` 末尾绘制。
- 改动点：`TacticalShotTrainer.UI.cs` 新增 `DrawToast()`，在 Stage 转换处赋值。

### 2.6 面板可收起（对应极简 HUD 原则）

- Tab 键或面板左缘小把手切换侧栏展开/收起；收起后只留顶部一条窄徽章条（当前拍数 + 最近判定徽章）和左下角现有 `DrawOrientationCue`。
- 球盘随之移入左下角小尺寸（约 1/4 屏宽），保证第一视角下仍能看到己方半场。
- 改动点：`PanelRect()` 加收起状态；`OnGUI` 布局分支。

## 3. 第二期：结构与进度（保留 IMGUI）

预计 2–3 个工作日。

### 3.1 情境课程路径（Duolingo 轻量化）

- 五个情境定义顺序：变线与下一拍 → 发短球后的网前分工 → 接杀后的防守转进攻 → 跟进与轮转 → 搭档失位后的补位。完成前一情境至少 2 拍解锁下一个；全部默认解锁的开关留在设置里（教学演示场景需要跳关）。
- 卡片网格据此显示「未解锁（灰色锁图标）/ 当前 / 已完成」三态。
- 改动点：2.2 的卡片 + `PlayerPrefs` 解锁键 + `DrawLessonCards` 三态。

### 3.2 回合小结卡（Aim Lab 结果面板轻量化）

- 一个情境打完一回合（`Stage.RallyEnded` 且回合数 ≥ 3）后弹一次小结：各拍徽章横向排列成时间线（Chess.com Game Review 的一步一步列表思路），下面给一句总结，按钮「再来一回合 / 换个情境」。
- 数据：新增一个轻量 `List<BadgeLevel>` 记录本回合各拍判定，回合结束清空。
- 改动点：`TacticalShotTrainer.UI.cs` 新增 `DrawSessionSummary()`；判定产生处追加记录。

## 4. 第三期（可选）：迁移到 uGUI

当前 IMGUI 已经做了按钮动效、tooltip、滑入动画，第一、二期继续用它成本最低。如果之后要加：滚动课程地图、动画更复杂的卡片 hover、设置页、双语切换——IMGUI 会越来越难维护，届时把侧栏和卡片网格重写为 uGUI（Canvas + Card prefab + TMP 文本），球盘改为 `RawImage` + 自定义绘制或保留为独立 IMGUI 覆盖层过渡。本期无固定排期，触发条件是上列需求出现两个以上。

## 5. 不做的事

- 不改教学文案内容、判定阈值、候选线路和弹道（`DoublesAnalysisLesson`、`DoublesRallyModel`、`DoublesInterceptModel` 全部不动）。
- 不做成就、积分、排行榜——教学产品先保证「看懂」，游戏化只保留进度标记。
- 不做设置页，除 2.6 的收起和现有 `reduceButtonMotion` 外不新增选项。

## 6. 验收方式

- 每期完成后跑一次 `Assets/Editor/BuildWindows.cs` 构建，确认无编译错误。
- 现有 `Tools/Validation` 冒烟脚本全部重跑一遍，确认教学行为无回归（界面改动不应影响输出日志）。
- 人工检查清单：每个 Stage 截图核对徽章颜色与文案；窗口拖到 1280×720 和 2560×1440 各看一遍卡片网格和收起态；`reduceButtonMotion` 开关各过一遍动画。

## 7. 实施顺序

2.1 → 2.2 → 2.5 → 2.3 → 2.4 → 2.6 → 3.1 → 3.2。每项独立提交，便于回滚。
