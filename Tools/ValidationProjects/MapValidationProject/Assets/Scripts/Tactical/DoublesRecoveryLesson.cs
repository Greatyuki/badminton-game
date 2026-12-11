using UnityEngine;

/// <summary>Authored examples for one overhead contact; not universal tactical rules.</summary>
public static class DoublesRecoveryLesson
{
    public enum Shot { Clear, Drop, Smash }
    public const float Floor = 0.13f;
    // Local X = court length, Z = width, our half is X < 0.
    public static readonly Vector3 Contact = new Vector3(-4.8f, 3.1f, -2f);
    public static readonly Vector3 ReceiverStart = new Vector3(-4.8f, Floor, -2f);
    public static readonly Vector3 PartnerStart = new Vector3(-1.5f, Floor, 0.35f);

    public sealed class Plan
    {
        public Shot Shot;
        public string Name;
        public Vector3 Landing;
        public float ArcLift, FlightTime;
        // Rect Y is court Z, not world height.
        public Rect Recovery, Threat;
        public Vector3 Partner, OpponentA, OpponentB;
        public string Reason, PartnerTask, ThreatNote;
    }

    public static Plan Get(Shot shot)
    {
        switch (shot)
        {
            case Shot.Clear:
                return new Plan {
                    Shot = shot, Name = "高远球", Landing = new Vector3(5.5f, Floor, 1.6f),
                    ArcLift = 3.8f, FlightTime = 2.3f,
                    Recovery = new Rect(-4.1f, -2.25f, 1.7f, 1.4f),
                    Partner = new Vector3(-3.25f, Floor, 1.5f),
                    OpponentA = new Vector3(1.3f, Floor, 0.4f),
                    OpponentB = new Vector3(4.8f, Floor, 1.6f),
                    Threat = new Rect(-4.3f, -0.55f, 2.5f, 1.1f),
                    Reason = "本例高远球给了对手后场下压机会。我方转左右防守，你守这一侧，不要退死底线，也别和搭档挤在中间。",
                    PartnerTask = "搭档后撤守另一侧；中路来球需要约定分工。",
                    ThreatNote = "红框提醒中路下压的交接风险；也要留意吊网前。不是对手必打的落点。"
                };
            case Shot.Drop:
                return new Plan {
                    Shot = shot, Name = "吊球", Landing = new Vector3(1.05f, Floor, -1.8f),
                    ArcLift = 1.6f, FlightTime = 1.7f,
                    Recovery = new Rect(-4.6f, -1.55f, 1.9f, 2.1f),
                    Partner = new Vector3(-1.05f, Floor, -1.1f),
                    OpponentA = new Vector3(1.05f, Floor, -1.8f),
                    OpponentB = new Vector3(3.2f, Floor, 0.8f),
                    Threat = new Rect(-1.8f, -2.7f, 1.4f, 2.1f),
                    Reason = "本例吊球过网低，搭档已经能接管网前。你向中后场回收，准备对方挑球；不要两人一起冲网。若吊球过高，需重新判断。",
                    PartnerTask = "搭档向吊球线路靠拢，准备接网前回球。",
                    ThreatNote = "红框是搭档需警惕的网前回复区；你负责后续挑球，不应抢同一块区域。"
                };
            default:
                return new Plan {
                    Shot = shot, Name = "杀球", Landing = new Vector3(5.2f, Floor, -2f),
                    ArcLift = 0f, FlightTime = 0.7f,
                    Recovery = new Rect(-4.7f, -1.95f, 1.7f, 1.9f),
                    Partner = new Vector3(-1.25f, Floor, -1.2f),
                    OpponentA = new Vector3(3.3f, Floor, -1.7f),
                    OpponentB = new Vector3(3.3f, Floor, 1.25f),
                    Threat = new Rect(-1.9f, -2.8f, 1.5f, 1.6f),
                    Reason = "本例为到位后的直线杀球，搭档有条件封网。你适度向内回收、保留后场覆盖，准备下一次下压或处理挑球。",
                    PartnerTask = "搭档靠近杀球线路封网，兼顾中路，不贴死球网。",
                    ThreatNote = "红框提醒直线挡网；搭档优先处理。你还要警惕快速平挡及被挑向另一侧后场。"
                };
        }
    }

    public static Vector3 Arc(Vector3 start, Vector3 end, float lift, float t)
    {
        t = Mathf.Clamp01(t);
        Vector3 point = Vector3.Lerp(start, end, t);
        point.y += 4f * t * (1f - t) * lift;
        return point;
    }

    public static bool IsOurCourt(Vector3 p) => p.x >= -6.7f && p.x < 0f && Mathf.Abs(p.z) <= 3.05f;

    public static bool IsRecommended(Plan plan, Vector3 p) =>
        p.x >= plan.Recovery.xMin && p.x <= plan.Recovery.xMax &&
        p.z >= plan.Recovery.yMin && p.z <= plan.Recovery.yMax;

    public static string Assess(Plan plan, Vector3 p)
    {
        if (!IsOurCourt(p)) return "请选择本方半场内的位置。";
        if (Vector2.Distance(new Vector2(p.x, p.z), new Vector2(plan.Partner.x, plan.Partner.z)) < 1f)
            return "与搭档过近：两人覆盖重叠，会给另一侧留下空档。";
        if (IsRecommended(plan, p))
            return "回位合理：进入了本例的建议范围，并与搭档保持分工。";
        if (p.x > plan.Recovery.xMax)
            return plan.Shot == Shot.Clear
                ? "站位偏前：对手有后场下压机会，先后撤与搭档形成左右防守。"
                : "站位偏前：网前已有搭档，向后回收，留出覆盖后场的空间。";
        if (p.x < plan.Recovery.xMin)
            return "站位偏后：别停在底线，适度向前回收，减少处理下一拍的移动距离。";
        return p.z < plan.Recovery.yMin
            ? "站位偏向边线：向内收一点，同时保留自己这一侧的覆盖。"
            : "横向回收过多：向击球这一侧调整，避免与搭档职责重叠。";
    }
}
