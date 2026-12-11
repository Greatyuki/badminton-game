using UnityEngine;

/// <summary>
/// Authored examples, not calibrated physics or AI predictions. Local +X points
/// toward the net from our side; -Z is the player's right. Quality assumptions
/// matter: choosing a shot name alone does not determine the next formation.
/// </summary>
public static class DoublesSituationLesson
{
    public const int Count = 3;
    public const float EyeHeight = 1.65f;
    const float Floor = DoublesRecoveryLesson.Floor;
    public enum Shot { Clear, Drop, Smash, Lift, Block, Drive, ShortServe }

    public sealed class Situation
    {
        public int Index;
        public string Title, Context, Observation;
        public Vector3 IncomingStart, Contact, PlayerStart, PartnerStart, OpponentAStart, OpponentBStart;
        public float IncomingLift, IncomingDuration, IncomingDeceleration;
        public Shot[] Options;
    }

    public sealed class Response
    {
        public Shot Shot;
        public string Name, Verdict, ShotReason, RecoveryReason, PartnerTask, ThreatNote;
        public bool Feasible;
        public Vector3 Landing, Partner, OpponentA, OpponentB;
        public float ArcLift, FlightTime;
        // Rect X/Y represent court X/Z; both regions stay in our half.
        public Rect Recovery, Threat;
    }

    public static Situation GetSituation(int index)
    {
        index = ((index % Count) + Count) % Count;
        switch (index)
        {
            case 0:
                return new Situation {
                    Index = index, Title = "情境 1 · 判断来球与进攻时机",
                    Context = "你在右后场，身体已调整到球后；搭档在前场中间。观察来球，再决定这一拍。",
                    Observation = "来球是偏短的高挑球，飞行较慢，能在身体前上方约 3 米处击球。你有准备时间，搭档也有封网条件。",
                    IncomingStart = new Vector3(1.6f, 1f, -1.2f), Contact = new Vector3(-3.9f, 3f, -1.5f),
                    PlayerStart = new Vector3(-4.55f, Floor, -1.15f), PartnerStart = new Vector3(-1.3f, Floor, 0.3f),
                    OpponentAStart = new Vector3(1.6f, Floor, -1.2f), OpponentBStart = new Vector3(4.5f, Floor, 1.2f),
                    IncomingLift = 2.8f, IncomingDuration = 1.9f, IncomingDeceleration = 0.55f,
                    Options = new[] { Shot.Clear, Shot.Drop, Shot.Smash }
                };
            case 1:
                return new Situation {
                    Index = index, Title = "情境 2 · 判断受压后的处理",
                    Context = "你刚退到右后场，还没有完全转好身体；搭档仍偏前。观察球与身体的相对位置。",
                    Observation = "来球快速压到底线附近，准备时间短；接触点约 2.4 米高，却已落在身体后侧。高度够不代表能充分发力下压。",
                    IncomingStart = new Vector3(4.7f, 2.5f, -1.7f), Contact = new Vector3(-5.9f, 2.4f, -2.2f),
                    PlayerStart = new Vector3(-5.55f, Floor, -1.85f), PartnerStart = new Vector3(-1.5f, Floor, 0.1f),
                    OpponentAStart = new Vector3(1.5f, Floor, 0.7f), OpponentBStart = new Vector3(4.7f, Floor, -1.7f),
                    IncomingLift = 1.6f, IncomingDuration = 0.95f, IncomingDeceleration = 0.38f,
                    Options = new[] { Shot.Clear, Shot.Drop, Shot.Smash }
                };
            default:
                return new Situation {
                    Index = index, Title = "情境 3 · 判断接杀与攻守转换",
                    Context = "你和搭档正左右防守，你负责右侧。注意对手击球后球速与到达身体的高度。",
                    Observation = "对手快速下压，球到你身前时仅约 0.8 米高。可用准备时间很短，需要从低点击球越过球网。",
                    IncomingStart = new Vector3(4f, 3.1f, -1.8f), Contact = new Vector3(-3.4f, 0.8f, -1.6f),
                    PlayerStart = new Vector3(-4.05f, Floor, -1.25f), PartnerStart = new Vector3(-3.7f, Floor, 1.45f),
                    OpponentAStart = new Vector3(1.3f, Floor, 0.1f), OpponentBStart = new Vector3(4f, Floor, -1.8f),
                    IncomingLift = 0f, IncomingDuration = 0.52f, IncomingDeceleration = 0.5f,
                    Options = new[] { Shot.Lift, Shot.Block, Shot.Drive }
                };
        }
    }

    public static Vector3 IncomingPosition(Situation situation, float t)
    {
        float time = Mathf.Clamp01(t);
        float deceleration = Mathf.Clamp(situation.IncomingDeceleration, 0f, 0.85f);
        float travel = time + deceleration * time * (1f - time);
        return DoublesRecoveryLesson.Arc(situation.IncomingStart, situation.Contact, situation.IncomingLift, travel);
    }

    public static float IncomingSpeed(Situation situation, float t)
    {
        float time = Mathf.Clamp01(t);
        float deceleration = Mathf.Clamp(situation.IncomingDeceleration, 0f, 0.85f);
        float travel = time + deceleration * time * (1f - time);
        Vector3 tangent = situation.Contact - situation.IncomingStart;
        tangent.y += 4f * situation.IncomingLift * (1f - 2f * travel);
        float travelRate = (1f + deceleration * (1f - 2f * time)) / Mathf.Max(0.01f, situation.IncomingDuration);
        return tangent.magnitude * travelRate;
    }

    public static string ShotName(Shot shot)
    {
        switch (shot)
        {
            case Shot.ShortServe: return "网前发短球";
            case Shot.Clear: return "高远球";
            case Shot.Drop: return "吊球";
            case Shot.Smash: return "杀球";
            case Shot.Lift: return "挑高球";
            case Shot.Block: return "挡网";
            case Shot.Drive: return "平抽";
            default: return "未知回球";
        }
    }

    public static Response Evaluate(Situation situation, Shot shot)
    {
        if (situation == null) situation = GetSituation(0);
        if (situation.Index == 2) return EvaluateDefense(shot);
        if (shot != Shot.Clear && shot != Shot.Drop && shot != Shot.Smash)
            return Unsupported(shot, "这一局面为后场头顶击球，请选择高远球、吊球或杀球。");
        bool pressured = situation.Index == 1;
        if (shot == Shot.Clear)
            return new Response {
                Shot = shot, Name = ShotName(shot), Feasible = true,
                Verdict = pressured ? "较稳妥 · 先争取调整时间" : "可以使用 · 主动权可能交出",
                ShotReason = pressured
                    ? "击球点已在身体后侧，强行下压不易打出质量。本例用高远球争取恢复时间；前提是尽量送到后场，短球仍会被继续进攻。"
                    : "到位的高点也可以打高远球调动或变节奏，但本例对方有时间组织下压，会放弃当前较好的进攻机会。",
                Landing = new Vector3(5.9f, Floor, pressured ? 1.7f : -1.5f),
                ArcLift = pressured ? 4.4f : 3.8f, FlightTime = pressured ? 2.45f : 2.2f,
                Recovery = pressured ? new Rect(-4.5f, -2.4f, 1.5f, 1.4f) : new Rect(-4.2f, -2.35f, 1.8f, 1.3f),
                Partner = new Vector3(pressured ? -3.75f : -3.3f, Floor, 1.45f),
                OpponentA = new Vector3(1.4f, Floor, 0.3f), OpponentB = new Vector3(5.2f, Floor, pressured ? 1.7f : -1.5f),
                Threat = new Rect(-4.4f, -0.6f, 2.5f, 1.2f),
                RecoveryReason = "球送高后，对方有下压机会。向中后场回收守右侧，与搭档形成左右防守；不要留在底线，也不要两人一起守网。",
                PartnerTask = "搭档退到另一侧防守；中路由谁接，需要根据来球与双方惯用手沟通。",
                ThreatNote = "留意中路杀球的交接，以及突然吊到前场。红框只提示其中一个风险区。"
            };
        if (shot == Shot.Drop)
            return new Response {
                Shot = shot, Name = ShotName(shot), Feasible = true,
                Verdict = pressured ? "有风险 · 被动吊球可能被抢网" : "可选变化 · 配合搭档控制网前",
                ShotReason = pressured
                    ? "身后击球不易控制吊球的贴网程度。本例回球偏慢、过网偏高，对手前场有抢点机会；如果能打出足够低的吊球，局面才会改善。"
                    : "有准备时间，能够用吊球迫使后撤中的对手上网。是否优于杀球还取决于落点、过网质量和对手反应。",
                Landing = new Vector3(1.1f, Floor, pressured ? -2.05f : -1.5f),
                ArcLift = pressured ? 3.1f : 1.6f, FlightTime = pressured ? 1.7f : 1.3f,
                Recovery = pressured ? new Rect(-4.3f, -2.3f, 1.8f, 1.5f) : new Rect(-4.4f, -1.9f, 2f, 1.7f),
                Partner = pressured ? new Vector3(-2.7f, Floor, 1.3f) : new Vector3(-1.2f, Floor, -1.05f),
                OpponentA = new Vector3(1.15f, Floor, pressured ? -2.05f : -1.5f), OpponentB = new Vector3(3.8f, Floor, 0.9f),
                Threat = new Rect(-2.1f, -2.8f, 1.6f, 1.5f),
                RecoveryReason = pressured
                    ? "这拍吊球没有建立进攻优势。先从底线向内恢复，准备对手推扑或挑后场，不能只因选了吊球就自动摆成进攻站位。"
                    : "搭档有条件接管网前。你向中后场回收，保留后场覆盖，准备对手挑球；不要跟着球一起冲网。",
                PartnerTask = pressured ? "搭档适当退开，防对手抢网后的推扑；看到实际球质再决定是否上前。" : "搭档向吊球线路靠拢，准备接网前回复，兼顾中路。",
                ThreatNote = pressured ? "对手可能抢到高点，推扑右侧与中间空档；红框提示近网风险，仍需兼顾后场。" : "直线网前回复由搭档优先处理；你同时留意对方挑向另一侧后场。"
            };
        return new Response {
            Shot = shot, Name = ShotName(shot), Feasible = true,
            Verdict = pressured ? "不利条件 · 勉强下压容易被反制" : "较适合 · 高点在前，可主动下压",
            ShotReason = pressured
                ? "球虽高，但击球点在身后，难以充分转体发力。本例只能打出较平、较慢的勉强下压，对手更容易平挡到空档。"
                : "偏短高球给了你在身体前上方击球的机会。本例直线下压与搭档封网相配合；仍应以落点和连续性为先，不必每拍都全力杀。",
            Landing = new Vector3(pressured ? 6f : 4.7f, Floor, pressured ? -2.2f : -1.5f),
            ArcLift = pressured ? 0.5f : 0f, FlightTime = pressured ? 0.95f : 0.62f,
            Recovery = pressured ? new Rect(-4.6f, -2.4f, 1.7f, 1.5f) : new Rect(-4.3f, -2f, 1.6f, 1.8f),
            Partner = pressured ? new Vector3(-2.45f, Floor, 0.75f) : new Vector3(-1.25f, Floor, -1.05f),
            OpponentA = new Vector3(3.1f, Floor, -1.6f), OpponentB = new Vector3(3.4f, Floor, 1.3f),
            Threat = pressured ? new Rect(-4.7f, 0.8f, 2f, 1.7f) : new Rect(-1.9f, -2.6f, 1.5f, 1.7f),
            RecoveryReason = pressured
                ? "先向中后场恢复平衡并准备平挡反击。杀球这个名称不代表已经获得进攻优势，回动要跟随这一拍的实际质量。"
                : "完成下压后适度向内回收，保留中后场覆盖，准备连续下压或处理挑球；搭档在前，不要两人挤到网前。",
            PartnerTask = pressured ? "搭档不要盲目贴网；适当退开并兼顾另一侧快球。" : "搭档靠近直线杀球线路封网，兼顾中路短球。",
            ThreatNote = pressured ? "重点警惕对手平挡到另一侧的空档，不能打完就留在底线看球。" : "先留意直线挡网由搭档接管，也要防平挡和挑向另一侧后场。"
        };
    }

    static Response EvaluateDefense(Shot shot)
    {
        if (shot == Shot.Lift)
            return new Response {
                Shot = shot, Name = ShotName(shot), Feasible = true, Verdict = "较稳妥 · 拉长准备时间",
                ShotReason = "低点击球时，挑高球可以争取恢复时间。本例挑得较深；如果挑短，对手会继续在有利位置进攻。",
                Landing = new Vector3(6.1f, Floor, 1.6f), ArcLift = 4.3f, FlightTime = 2.15f,
                Recovery = new Rect(-4.3f, -2.3f, 1.7f, 1.5f), Partner = new Vector3(-3.55f, Floor, 1.45f),
                OpponentA = new Vector3(1.3f, Floor, 0.4f), OpponentB = new Vector3(5.3f, Floor, 1.6f),
                Threat = new Rect(-4.4f, -0.6f, 2.4f, 1.2f),
                RecoveryReason = "保持左右防守，向合适的防守深度回收并准备下一次下压。不要看到球飞高就跟上网。",
                PartnerTask = "搭档守另一侧，根据对手击球位置一起微调，中路及时沟通。",
                ThreatNote = "对方仍可能杀中路或吊网前。挑球为你争取时间，并没有直接结束对方进攻。"
            };
        if (shot == Shot.Block)
            return new Response {
                Shot = shot, Name = ShotName(shot), Feasible = true, Verdict = "可尝试转换 · 取决于挡网质量",
                ShotReason = "用低点击球挡到直线网前，有机会迫使对手从低处起球。本例假设挡网够低、对方前场没有抢到高点；对手若封得近，这个选择风险更高。",
                Landing = new Vector3(1.5f, Floor, -1.6f), ArcLift = 1.55f, FlightTime = 0.95f,
                Recovery = new Rect(-2.1f, -2.25f, 1.1f, 1.3f), Partner = new Vector3(-3.95f, Floor, 0.55f),
                OpponentA = new Vector3(1.5f, Floor, -1.6f), OpponentB = new Vector3(3.7f, Floor, 0.7f),
                Threat = new Rect(-4.8f, 0.45f, 1.8f, 2f),
                RecoveryReason = "本例挡网后你可以向前跟进接管网前，搭档转到中后场补位。跟进要以对方无法高点扑球为前提，不要一挡就无条件冲网。",
                PartnerTask = "搭档向中后场轮转，准备处理挑球，尤其是另一侧后场；与你形成前后分工。",
                ThreatNote = "防对手挑向另一侧后场，由搭档优先补位；你也要准备网前对搓或及时停步防扑。"
            };
        if (shot == Shot.Drive)
            return new Response {
                Shot = shot, Name = ShotName(shot), Feasible = true, Verdict = "风险较高 · 低点反抽易被拦截",
                ShotReason = "来球已低于网口，反抽必须先向上送。示意轨迹虽能过网，却经过对手可拦截的高度；只有发现空档且有控制能力时才值得尝试。",
                Landing = new Vector3(6.1f, Floor, -2.3f), ArcLift = 1.18f, FlightTime = 0.78f,
                Recovery = new Rect(-4.1f, -2.35f, 1.5f, 1.5f), Partner = new Vector3(-3.4f, Floor, 1.4f),
                OpponentA = new Vector3(1.8f, Floor, -1.5f), OpponentB = new Vector3(3.8f, Floor, 0.8f),
                Threat = new Rect(-3.6f, -0.65f, 2.7f, 1.3f),
                RecoveryReason = "回球快，对手也可能很快拦回。小幅回收、保持平衡和左右覆盖，先准备下一拍，不要急着转成前后进攻。",
                PartnerTask = "搭档保持另一侧覆盖，准备快节奏连挡，并留意中路交接。",
                ThreatNote = "对手前场可能直接拦截到中路或身体附近；远端落点只代表没有被拦截时的延伸。"
            };
        return Unsupported(shot, "来球已低于网口，不能把这一接触点当作头顶杀球或吊球。可选挑高、挡网或有风险的反抽。");
    }

    static Response Unsupported(Shot shot, string reason)
    {
        return new Response {
            Shot = shot, Name = ShotName(shot), Feasible = false,
            Verdict = "不适用于当前击球条件", ShotReason = reason,
            RecoveryReason = "先根据来球高度与身体位置选择可执行的回球。", PartnerTask = "", ThreatNote = ""
        };
    }

    public static bool IsRecommended(Response response, Vector3 point)
    {
        return response != null && response.Feasible && DoublesRecoveryLesson.IsOurCourt(point) &&
            point.x >= response.Recovery.xMin && point.x <= response.Recovery.xMax &&
            point.z >= response.Recovery.yMin && point.z <= response.Recovery.yMax;
    }

    public static string AssessRecovery(Response response, Vector3 point)
    {
        if (response == null || !response.Feasible) return "请先选择适合当前击球条件的回球。";
        if (!DoublesRecoveryLesson.IsOurCourt(point)) return "请回到本方场地内。";
        if (Vector2.Distance(new Vector2(point.x, point.z), new Vector2(response.Partner.x, response.Partner.z)) < 1f)
            return "与搭档过近：两人覆盖重叠，需要留出各自负责的区域。";
        if (IsRecommended(response, point)) return "本例回位合理：与搭档形成了相应分工。实际仍要随对手下一拍调整。";
        if (point.x > response.Recovery.xMax)
            return response.Shot == Shot.Block
                ? "跟得太贴网：保留启动空间，先看对方能否抢到高点，再决定继续上前。"
                : "站位偏前：本例需要你保留中后场覆盖，不能只追着球向前。";
        if (point.x < response.Recovery.xMin)
            return response.Shot == Shot.Block
                ? "本例可以再向前跟进：搭档已补中后场，你负责接管网前，但仍需看挡网质量。"
                : "站位偏后：适度向前恢复，不要留在底线，缩短应对下一拍的距离。";
        return point.z < response.Recovery.yMin
            ? "过于靠近右边线：向内回收一点，保留右侧覆盖并兼顾中路。"
            : "横向回收过多：回到本例应负责的一侧，避免与搭档挤在同一区域。";
    }
}
