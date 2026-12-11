using System;
using UnityEngine;
using Situation = DoublesSituationLesson.Situation;
using Response = DoublesSituationLesson.Response;
using Shot = DoublesSituationLesson.Shot;
using Exchange = DoublesRallyModel.Exchange;
using ReturnRoute = DoublesRallyModel.ReturnRoute;

/// <summary>
/// Authored doubles analysis. Source IDs describe coaching principles only;
/// trajectories, preferences and movement envelopes are uncalibrated game assumptions.
/// No position is a pass/fail answer and no report predicts a real player's reach.
/// </summary>
public static class DoublesAnalysisLesson
{
    public enum OpponentStyle { Smash, Net, Drop }
    public enum Lesson { ChangeLine, ServeNet, DefenseTransition, Rotation, CoverPartner }
    public enum Direction { Straight, Cross, Middle }
    public enum Handling { Active, Limited, Difficult }
    const float Floor = DoublesRecoveryLesson.Floor;

    public sealed class MotionInfo
    {
        public string Name, Preparation, Contact, Recovery, SourceId;
    }

    public sealed class HandlingReport
    {
        public Handling Level;
        public string Label, Consequence, Instruction;
        public string SourceId, ReturnType;
        public Vector3 SuggestedFeet, Contact;
        public float MovementDistance, AvailableTime, NeededTime;
        public bool PartnerConflict;
        public MotionInfo Motion;
    }

    public static string LessonName(Lesson lesson)
    {
        switch (lesson)
        {
            case Lesson.ChangeLine: return "变线与下一拍";
            case Lesson.ServeNet: return "发短球后的网前分工";
            case Lesson.DefenseTransition: return "接杀后的防守转进攻";
            case Lesson.Rotation: return "跟进与轮转";
            case Lesson.CoverPartner: return "搭档失位后的补位";
            default: throw new ArgumentOutOfRangeException(nameof(lesson));
        }
    }

    public static string OpponentName(OpponentStyle style)
    {
        switch (style)
        {
            case OpponentStyle.Smash: return "偏爱杀球";
            case OpponentStyle.Net: return "偏爱网前施压";
            case OpponentStyle.Drop: return "偏爱吊球";
            default: throw new ArgumentOutOfRangeException(nameof(style));
        }
    }

    public static string DirectionName(Direction direction)
    {
        switch (direction)
        {
            case Direction.Straight: return "直线";
            case Direction.Cross: return "斜线";
            case Direction.Middle: return "中路";
            default: throw new ArgumentOutOfRangeException(nameof(direction));
        }
    }

    public static Situation GetOpening(Lesson lesson)
    {
        // GetSituation creates a fresh object; no stock scenario is modified in place.
        Situation s = DoublesSituationLesson.GetSituation(
            lesson == Lesson.DefenseTransition || lesson == Lesson.Rotation ? 2 : 0);
        s.Title = LessonName(lesson);
        switch (lesson)
        {
            case Lesson.ChangeLine:
                s.Context = "搭档在前场，比较直线、斜线与中路的后续覆盖。";
                s.Observation = "来球在身前高处，可比较线路，不预设变线更好。";
                break;
            case Lesson.ServeNet:
                s.Index = 2;
                s.Context = "你发斜对角短球，观察接发后哪一球由你处理。";
                s.Observation = "先发短球，再判断网前和后场的分工。";
                s.Contact = new Vector3(-1.3f, 0.95f, 1.4f);
                // Feet stay behind the short service line; the racket may reach in front.
                s.PlayerStart = new Vector3(-2.15f, Floor, 1.35f);
                s.PartnerStart = new Vector3(-4.15f, Floor, 0.25f);
                s.OpponentAStart = new Vector3(2.45f, Floor, -1.35f);
                s.OpponentBStart = new Vector3(4.6f, Floor, 0.55f);
                s.IncomingStart = s.Contact;
                s.IncomingLift = 0f;
                s.IncomingDuration = 0f;
                s.IncomingDeceleration = 0f;
                s.Options = new[] { Shot.ShortServe };
                break;
            case Lesson.DefenseTransition:
                s.Context = "两人并排接杀，比较挡网、挑球与反抽。";
                s.Observation = "低点回球的质量，决定能否跟进转攻。";
                break;
            case Lesson.Rotation:
                s.Context = "你在中场遇到短回复，搭档在另一侧，比较跟进条件。";
                s.Observation = "挡网够低才可能上前，搭档必须同时补中后场。";
                s.Contact = new Vector3(-2.35f, 1.05f, -1.7f);
                s.PlayerStart = new Vector3(-3f, Floor, -1.4f);
                s.PartnerStart = new Vector3(-2.3f, Floor, 1.6f);
                s.IncomingStart = new Vector3(1.55f, 1.25f, -1.45f);
                s.IncomingLift = DoublesRallyModel.SafeLift(s.IncomingStart, s.Contact, 0.5f);
                s.IncomingDuration = 1.15f;
                s.IncomingDeceleration = 0.3f;
                s.OpponentAStart = new Vector3(1.9f, Floor, -1.3f);
                s.OpponentBStart = new Vector3(4.2f, Floor, 1.15f);
                break;
            case Lesson.CoverPartner:
                s.Context = "搭档被拉到左边线，你处理右侧高球并补中路。";
                s.Observation = "比较回球留下的时间，不把搭档瞬间当作已经归位。";
                s.Contact = new Vector3(-4.1f, 2.8f, -1.05f);
                s.PlayerStart = new Vector3(-4.65f, Floor, -0.8f);
                s.PartnerStart = new Vector3(-2.6f, Floor, 2.55f);
                s.IncomingStart = new Vector3(3.85f, 2.45f, 1.4f);
                s.IncomingLift = 2f;
                s.IncomingDuration = 1.65f;
                s.IncomingDeceleration = 0.35f;
                s.OpponentAStart = new Vector3(1.5f, Floor, -0.3f);
                s.OpponentBStart = new Vector3(4.2f, Floor, 1.3f);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(lesson));
        }
        return s;
    }

    public static bool IsServe(Lesson lesson, int shotNumber) => lesson == Lesson.ServeNet && shotNumber == 1;

    public static Response Evaluate(Situation situation, Shot shot, Direction direction, bool serve)
    {
        if (situation == null) throw new ArgumentNullException(nameof(situation));
        if (serve)
        {
            if (shot != Shot.ShortServe)
                return new Response { Shot = shot, Name = DoublesSituationLesson.ShotName(shot), Feasible = false,
                    ShotReason = "这一拍是发球，不是接发来球。", RecoveryReason = "先选择斜对角发短球。" };
            var serveResponse = new Response {
                Shot = shot, Name = "发短球", Feasible = true, Verdict = "斜对角发短球",
                Landing = new Vector3(2.15f, Floor, situation.Contact.z >= 0f ? -1.4f : 1.4f),
                FlightTime = 1.05f, Partner = situation.PartnerStart,
                OpponentA = situation.OpponentAStart, OpponentB = situation.OpponentBStart,
                ShotReason = "短球若偏高，对手可能抢网或推向中场。",
                RecoveryReason = "发球后准备拦网，后场交给搭档并随接发调整。",
                PartnerTask = "搭档留中后场，准备接推球或挑球。", ThreatNote = "留意接发推中路。"
            };
            serveResponse.ArcLift = DoublesRallyModel.SafeLift(situation.Contact, serveResponse.Landing, 0f);
            return serveResponse;
        }
        if (shot == Shot.ShortServe)
            return new Response { Shot = shot, Name = "发短球", Feasible = false,
                ShotReason = "连续回合不能再次发球。", RecoveryReason = "按当前击球高度选择回球。" };
        Response response = DoublesRallyModel.EvaluateNext(situation, shot);
        if (!response.Feasible) return response;
        float lane = Mathf.Clamp(situation.Contact.z, -2.4f, 2.4f);
        float straightDistance = Vector3.Distance(situation.Contact, response.Landing);
        response.Landing.z = direction == Direction.Middle ? 0f
            : direction == Direction.Cross ? (Mathf.Abs(lane) < 0.3f ? 1.65f : -lane) : lane;
        // Preserve approximate teaching speed when extending a diagonal route.
        response.FlightTime *= Mathf.Clamp(Vector3.Distance(situation.Contact, response.Landing)
            / Mathf.Max(0.1f, straightDistance), 0.85f, 1.3f);
        response.ArcLift = DoublesRallyModel.SafeLift(situation.Contact, response.Landing, response.ArcLift);
        response.Name = DirectionName(direction) + DoublesSituationLesson.ShotName(shot);
        if (direction == Direction.Cross)
            response.ShotReason = "斜线可调动对手，也可能留下直线空档。";
        else if (direction == Direction.Middle)
            response.ShotReason = "中路可能压缩回球角度，但对手仍可抢早拦截。";
        return response;
    }

    public static Exchange BuildExchange(Situation situation, Response response, Vector3 player, Lesson lesson, bool serve)
    {
        if (situation == null || response == null || !response.Feasible)
            throw new ArgumentException("A situation and feasible response are required.");
        // Legacy Build uses the shot enum to choose a front-role candidate set.
        // The temporary copy changes that selection only; the actual shot stays ShortServe.
        Response formationResponse = serve ? CopyAsBlock(response) : response;
        Exchange exchange = DoublesRallyModel.Build(situation, formationResponse, player);
        if (serve)
        {
            exchange.PartnerPosition = new Vector3(-4.05f, Floor, 0.1f);
            exchange.SourceId = "PROJECT-SERVE-NET";
            exchange.Consequence = "接发可回网前或推中路，发球者不必追所有球。";
            exchange.Instruction = "准备网前拦截，让搭档覆盖后场并沟通中路。";
        }
        else if (lesson == Lesson.Rotation && response.Shot == Shot.Block)
        {
            bool cross = situation.Contact.z * response.Landing.z < -0.2f;
            if (cross)
            {
                // A cross block can be nearer the partner: preserve that alternative.
                exchange.PartnerPosition = new Vector3(-1.5f, Floor, Mathf.Clamp(response.Landing.z * 0.7f, -1.8f, 1.8f));
                exchange.Routes = RearRoutes(exchange.OpponentContact, player.z);
                exchange.RecommendedPosition = new Vector3(-3.8f, Floor, Mathf.Clamp(player.z * 0.55f, -1.4f, 1.4f));
                exchange.Consequence = "斜挡靠近搭档时，搭档可能更适合接管网前。";
                exchange.Instruction = "先确认搭档前压，再回中后场补覆盖。";
            }
            else
            {
                exchange.Consequence = "这拍低挡可给你跟进机会，后场随之需要补位。";
                exchange.Instruction = "看对方触球高度再跟进，让搭档移向中后场。";
            }
            exchange.SourceId = "BWF-L1-COUNTER";
        }
        else if (lesson == Lesson.CoverPartner)
        {
            // Bound the partner's recovery by outgoing time, not a formation teleport.
            Vector3 target = response.Shot == Shot.Clear || response.Shot == Shot.Lift || response.Shot == Shot.Drive
                ? new Vector3(-3.5f, Floor, 1.45f) : new Vector3(-1.8f, Floor, 0.65f);
            exchange.PartnerPosition = Vector3.MoveTowards(situation.PartnerStart, target,
                DoublesRallyModel.MoveSpeed * Mathf.Max(0f, exchange.TimeToOpponent - DoublesRallyModel.ReactionDelay));
            exchange.RecommendedPosition.z = Mathf.Min(exchange.RecommendedPosition.z, 0.35f);
            exchange.SourceId = "BWF-L1-BASE";
            exchange.Consequence = "搭档从边线恢复需要时间，中路暂时可能暴露。";
            exchange.Instruction = "兼顾中路空档，等搭档归位后再恢复常规分工。";
        }
        if (!serve && response.Shot == Shot.Block && lesson != Lesson.Rotation
            && situation.Contact.z * response.Landing.z < -0.2f)
        {
            exchange.PartnerPosition = new Vector3(-1.5f, Floor, Mathf.Clamp(response.Landing.z * 0.7f, -1.8f, 1.8f));
            exchange.Routes = RearRoutes(exchange.OpponentContact, player.z);
            exchange.RecommendedPosition = new Vector3(-3.8f, Floor, player.z * 0.5f);
            exchange.SourceId = "BWF-L1-COUNTER";
            exchange.Consequence = "斜挡后搭档可能更接近网前回复。";
            exchange.Instruction = "先分清谁跟进，另一人补中后场。";
        }
        exchange.RecoveryTravelTime = Distance(player, exchange.RecommendedPosition) / DoublesRallyModel.MoveSpeed;
        return exchange;
    }

    public static ReturnRoute SelectReturn(Exchange exchange, OpponentStyle style, int branchSeed)
    {
        if (exchange == null || exchange.Routes == null) throw new ArgumentNullException(nameof(exchange));
        float total = 0f;
        foreach (ReturnRoute route in exchange.Routes) if (LegalRoute(exchange, route)) total += Weight(route, style);
        if (total <= 0f) throw new InvalidOperationException("No valid example return is available.");
        // A fixed checkpoint seed makes comparison repeatable and never reads the player's recovery.
        uint hash = unchecked((uint)branchSeed + 0x9e3779b9u);
        hash ^= hash >> 16; hash = unchecked(hash * 0x7feb352du); hash ^= hash >> 15;
        float draw = (hash & 0x00ffffffu) / 16777216f * total;
        ReturnRoute last = null;
        foreach (ReturnRoute route in exchange.Routes)
        {
            if (!LegalRoute(exchange, route)) continue;
            last = route;
            draw -= Weight(route, style);
            if (draw < 0f) return route;
        }
        return last;
    }

    static float Weight(ReturnRoute route, OpponentStyle style)
    {
        ReturnType type = ClassifyReturn(route);
        bool overhead = route.Start.y > 1.75f;
        // These are teaching preferences, not match probabilities. The style only
        // changes which legal tactical branch is shown more often.
        switch (style)
        {
            case OpponentStyle.Smash:
                return type == ReturnType.DownwardAttack ? 10f
                    : type == ReturnType.DriveMiddle ? 4f
                    : type == ReturnType.NetPressure ? 2f : 1f;
            case OpponentStyle.Net:
                return type == ReturnType.NetPressure ? 10f
                    : type == ReturnType.DriveMiddle ? 5f
                    : type == ReturnType.DownwardAttack ? 2f : 1f;
            case OpponentStyle.Drop:
                // A dropshot requires an overhead contact; low-contact branches
                // must not be labelled as a drop merely because they are short.
                return type == ReturnType.NetPressure && overhead ? 10f
                    : type == ReturnType.NetPressure ? 3f
                    : type == ReturnType.DriveMiddle ? 2f : 1f;
            default: return 1f;
        }
    }

    enum ReturnType { DownwardAttack, NetPressure, DriveMiddle, RearLift, Neutral }

    static ReturnType ClassifyReturn(ReturnRoute route)
    {
        if (route == null) return ReturnType.Neutral;
        string name = route.Name ?? string.Empty;
        if (name.Contains("下压") || (route.Contact.y < 1.05f && route.Duration < 0.82f))
            return ReturnType.DownwardAttack;
        if (name.Contains("网前") || (route.Contact.x > -2.1f && route.Contact.y < 1.45f))
            return ReturnType.NetPressure;
        if (name.Contains("推球") || name.Contains("平挡")
            || (route.Contact.y < 1.45f && route.Duration < 1.05f))
            return ReturnType.DriveMiddle;
        if (name.Contains("挑后场") || name.Contains("后场球") || route.Contact.y >= 2.2f)
            return ReturnType.RearLift;
        return ReturnType.Neutral;
    }

    static bool LegalRoute(Exchange exchange, ReturnRoute route)
    {
        if (route == null || !Finite(route.Start) || !Finite(route.Contact) || !Finite(route.ReceivePosition)
            || float.IsNaN(route.Duration) || float.IsInfinity(route.Duration) || route.Duration <= 0f
            || float.IsNaN(route.Lift) || float.IsInfinity(route.Lift) || route.Lift < 0f
            || route.Start.x <= 0f || route.Start.y < Floor || route.Contact.y < Floor
            || !DoublesRecoveryLesson.IsOurCourt(route.Contact) || !DoublesRecoveryLesson.IsOurCourt(route.ReceivePosition)
            || Vector3.Distance(route.Start, exchange.OpponentContact) > 0.02f) return false;
        float crossing = -route.Start.x / (route.Contact.x - route.Start.x);
        return crossing > 0f && crossing < 1f
            && DoublesRallyModel.Position(route, crossing).y >= 1.55f;
    }

    /// <summary>Illustrative swing/lunge allowance; not a binary collision or a real-world standard.</summary>
    public static float ReachRadius(ReturnRoute route)
    {
        if (route == null) throw new ArgumentNullException(nameof(route));
        return route.Contact.y < 1.4f ? 1.25f : 0.9f;
    }

    public static HandlingReport Assess(Exchange exchange, ReturnRoute route, Vector3 recovery)
    {
        if (exchange == null || route == null) throw new ArgumentNullException(exchange == null ? nameof(exchange) : nameof(route));
        if (!Finite(recovery)) throw new ArgumentException("The recovery point must be finite.", nameof(recovery));
        float distance = Distance(recovery, route.Contact);
        float recoveryTime = Distance(exchange.RecoveryStart, recovery) / DoublesRallyModel.MoveSpeed;
        float available = Mathf.Max(0f, route.Duration - Mathf.Max(0f, recoveryTime - exchange.TimeToOpponent));
        float travel = Mathf.Max(0f, distance - ReachRadius(route));
        float needed = DoublesRallyModel.ReactionDelay + travel / DoublesRallyModel.MoveSpeed;
        float comfortable = DoublesRallyModel.ReactionDelay + Mathf.Max(0f, distance - 0.5f) / DoublesRallyModel.MoveSpeed;
        Handling level = comfortable + 0.12f <= available ? Handling.Active
            : needed <= available + 0.22f ? Handling.Limited : Handling.Difficult;
        bool conflict = Distance(recovery, exchange.PartnerPosition) < 1f;
        var report = new HandlingReport {
            Level = level, Label = level == Handling.Active ? "主动处理" : level == Handling.Limited ? "处理受限" : "到位困难（估计）",
            SuggestedFeet = route.ReceivePosition, Contact = route.Contact,
            MovementDistance = travel, AvailableTime = available, NeededTime = needed,
            PartnerConflict = conflict,
            Motion = ReceiveMotion(route, level)
        };
        ApplyReturnTeaching(report, exchange, route, level, conflict);
        return report;
    }

    static void ApplyReturnTeaching(HandlingReport report, Exchange exchange, ReturnRoute route,
        Handling level, bool conflict)
    {
        ReturnType type = ClassifyReturn(route);
        report.ReturnType = type == ReturnType.DownwardAttack ? "下压防守"
            : type == ReturnType.NetPressure ? "网前施压"
            : type == ReturnType.DriveMiddle ? "平快/中路"
            : type == ReturnType.RearLift ? "挑高轮转" : "基础覆盖";

        switch (type)
        {
            case ReturnType.DownwardAttack:
                report.SourceId = "BWF-L1-DEFENCE";
                report.Consequence = "对手在较早、较低点压回，直线和中路可能继续承受压力。";
                report.Instruction = "两人保持左右防守，随球侧整体横移，先守直线和中路。";
                break;
            case ReturnType.NetPressure:
                bool defensiveFormation = HasRearLiftBranch(exchange);
                report.SourceId = defensiveFormation ? "BWF-L1-DEFENCE" : "BWF-L1-CHANNEL";
                report.Consequence = defensiveFormation
                    ? "低平球落到前场，可能继续压迫防守并逼出挑球。"
                    : "球落在中前场，下一拍可能继续抢网或逼你挑高。";
                report.Instruction = defensiveFormation
                    ? "两人继续并排，随球侧整体横移，近球者先处理并封住中路。"
                    : "前场者抢早封网，后场者补中后场；斜线球先明确由谁处理。";
                break;
            case ReturnType.DriveMiddle:
                report.SourceId = "BWF-L1-COUNTER";
                report.Consequence = "平快球会压缩反应时间，并可能把中路责任交给两人判断。";
                report.Instruction = "先约定中路优先权，守住击球者一侧，避免两人抢同一点。";
                break;
            case ReturnType.RearLift:
                report.SourceId = "BWF-L1-ROTATION";
                report.Consequence = "对手挑高会把回合拉到中后场，前后站位需要重新建立。";
                report.Instruction = "后场者接管中后场，前场者向球侧并向中路补位。";
                break;
            default:
                report.SourceId = "BWF-L1-BASE";
                report.Consequence = "对手的落点会改变下一拍的前后场责任，固定站位可能留下空档。";
                report.Instruction = "保持可前后转换的基础站位，按对方触球高度决定谁先启动。";
                break;
        }

        // The timing model qualifies the advice; it never turns a coordinate
        // comparison into a claim that the player cannot reach the shuttle.
        if (level == Handling.Limited)
            report.Instruction = "当前到位时间较紧，先在身前稳住触球，再执行：" + report.Instruction;
        else if (level == Handling.Difficult)
            report.Instruction = "当前到位偏晚，优先争取时间并执行：" + report.Instruction;
        if (conflict)
            report.Instruction = "先沟通中路优先权，避免两人抢球；" + report.Instruction;
    }

    static bool HasRearLiftBranch(Exchange exchange)
    {
        if (exchange == null || exchange.Routes == null) return false;
        foreach (ReturnRoute route in exchange.Routes)
            if (ClassifyReturn(route) == ReturnType.RearLift) return true;
        return false;
    }

    public static MotionInfo GetMotion(Situation situation, Shot shot, bool serve)
    {
        if (situation == null) throw new ArgumentNullException(nameof(situation));
        if (serve) return new MotionInfo { Name = "反手短发球示意", Preparation = "站在线后，持球与拍面靠近。",
            Contact = "低位轻送到斜对角发球区。", Recovery = "收拍准备网前，搭档留后。", SourceId = "PROJECT-SERVE-MOTION" };
        bool overhead = situation.Contact.y >= 1.65f;
        bool behind = overhead && situation.Contact.x < situation.PlayerStart.x + 0.15f;
        return new MotionInfo {
            Name = overhead ? "头顶击球示意" : situation.Contact.x > -2.8f ? "上网跨步击球示意" : "接杀伸拍示意",
            Preparation = behind ? "来球已压到身后，先维持平衡并缩短准备动作。"
                : overhead ? "有时间时调整到球后，侧身准备。" : "降低重心，拍头在身前准备。",
            Contact = overhead ? (behind ? "受压时减少强行发力，比较可控制的回球。"
                : shot == Shot.Smash ? "争取在击球肩前上方下压。" : "在击球肩上方或略前触球。")
                : shot == Shot.Lift ? "身前低点击球，向上送深。" : shot == Shot.Block ? "身前控拍，卸力送向网前。" : "身前短挥拍，留意对方拦截。",
            Recovery = shot == Shot.Block ? "先恢复平衡，再看球质决定跟进。" : "落地恢复平衡，按搭档分工回动。",
            SourceId = overhead ? "BWF-L1-CONTACT" : "PROJECT-LOW-CONTACT-MOTION"
        };
    }

    static MotionInfo ReceiveMotion(ReturnRoute route, Handling level) => new MotionInfo {
        Name = route.Contact.y >= 1.65f ? "头顶接球准备" : route.Contact.x > -2.8f ? "上网跨步准备" : "防守接球准备",
        Preparation = "观察出拍，向来球方向启动。",
        Contact = level == Handling.Active ? "调整身体，让击球点留在身前。" : "用跨步或伸拍扩大处理空间。",
        Recovery = "击球后先恢复平衡，再判断分工。",
        SourceId = "BWF-L1-BASE"
    };

    static Response CopyAsBlock(Response source) => new Response {
        Shot = Shot.Block, Name = source.Name, Feasible = source.Feasible, Landing = source.Landing,
        Partner = source.Partner, OpponentA = source.OpponentA, OpponentB = source.OpponentB,
        ArcLift = source.ArcLift, FlightTime = source.FlightTime
    };

    static ReturnRoute[] RearRoutes(Vector3 start, float side) => new[] {
        MakeRoute("本侧挑后场", start, new Vector3(-5.25f, 2.6f, side <= 0f ? -1.5f : 1.5f), 2.8f, 1.95f),
        MakeRoute("另一侧挑后场", start, new Vector3(-5.1f, 2.6f, side <= 0f ? 1.4f : -1.4f), 2.8f, 2.1f),
        MakeRoute("中路推球", start, new Vector3(-3.25f, 1.1f, 0f), 0.3f, 0.95f)
    };

    static ReturnRoute MakeRoute(string name, Vector3 start, Vector3 contact, float lift, float duration) => new ReturnRoute {
        Name = name, Start = start, Contact = contact, Duration = duration,
        Lift = DoublesRallyModel.SafeLift(start, contact, lift),
        ReceivePosition = new Vector3(contact.x - 0.45f, Floor, contact.z + (contact.z <= 0f ? 0.15f : -0.15f)),
        SourceId = "BWF-L1-COUNTER"
    };

    static bool Finite(Vector3 v) => !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z)
        && !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);
    static float Distance(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
}
