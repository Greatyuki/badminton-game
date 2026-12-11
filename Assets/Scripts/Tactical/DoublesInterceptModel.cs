using System;
using UnityEngine;
using Situation = DoublesSituationLesson.Situation;
using Shot = DoublesSituationLesson.Shot;

/// <summary>
/// Where a player standing on a chosen spot actually meets the incoming shuttle,
/// and the teaching verdicts for that spot and the shot played from it.
/// Zone borders, reach, timing and shot rankings are uncalibrated PROJECT
/// assumptions. The authored contact of a situation is the reference ideal.
/// </summary>
public static class DoublesInterceptModel
{
    public const float MaxOverheadContact = 3.0f;
    public const float MinContact = 0.3f;
    public const float ComfortMargin = 0.15f;
    public const float NetZoneDepth = -2.2f;
    public const float RearZoneDepth = -4.2f;
    public const float MiddleLaneHalfWidth = 0.9f;
    public const string SourceId = "PROJECT-INTERCEPT-ZONE";
    const float Floor = DoublesRecoveryLesson.Floor;
    const float SampleStep = 0.005f;
    const float Epsilon = 0.0001f;

    public enum Depth { Net, Mid, Rear }
    public enum Lane { Right, Middle, Left }
    public enum PositionVerdict { Unreachable, Passive, Reasonable, Arrived }
    public enum MissReason { None, TooLate, TooFarForward, TooDeep, OffLine }
    public enum ContactClass { OverheadActive, OverheadPressed, Mid, Low }

    public sealed class Intercept
    {
        public Vector3 Feet, Contact;
        public float Time, Arrival, Margin, Score, Parameter;
        public bool Reachable, InFront, Stretched;
        public MissReason Miss;
    }

    /// <summary>Point on the flight at parameter t; t above 1 continues past the authored contact.</summary>
    public static Vector3 Position(Situation situation, float t)
    {
        // Vector3.Lerp clamps t, which would pin the whole continuation to the authored contact.
        Vector3 point = Vector3.LerpUnclamped(situation.IncomingStart, situation.Contact, t);
        point.y += 4f * t * (1f - t) * situation.IncomingLift;
        return point;
    }

    public static float TimeAt(Situation situation, float t)
    {
        float deceleration = Mathf.Clamp(situation.IncomingDeceleration, 0f, 0.85f);
        if (t <= 1f) return situation.IncomingDuration * (t + deceleration * t * (1f - t));
        return situation.IncomingDuration * (1f + (t - 1f) * (1f - deceleration));
    }

    public static float LandingT(Situation situation)
    {
        if (situation.Contact.y <= Floor + Epsilon) return 1f;
        for (int i = 1; i * SampleStep < 4f; i++)
        {
            float t = 1f + i * SampleStep;
            if (Position(situation, t).y <= Floor) return t;
        }
        return 1f;
    }

    public static Vector3 ReferenceFeet(Vector3 contact) => new Vector3(contact.x - 0.45f, Floor,
        contact.z + (contact.z <= 0f ? 0.15f : -0.15f));

    public static Intercept Reference(Situation situation)
    {
        Vector3 feet = ReferenceFeet(situation.Contact);
        float arrival = Arrival(situation.PlayerStart, feet);
        return new Intercept {
            Feet = feet, Contact = situation.Contact, Time = situation.IncomingDuration, Parameter = 1f,
            Arrival = arrival, Margin = situation.IncomingDuration - arrival,
            Reachable = situation.IncomingDuration + Epsilon >= arrival, InFront = true
        };
    }

    public static Intercept Resolve(Situation situation, Vector3 feet)
    {
        if (situation == null) throw new ArgumentNullException(nameof(situation));
        float arrival = Arrival(situation.PlayerStart, feet);
        float landing = LandingT(situation);
        Intercept best = null;
        bool withinReach = false;
        // Integer stepping keeps t == 1 exact; accumulated floats skipped the apex sample.
        for (int i = 0; ; i++)
        {
            float t = i * SampleStep;
            if (t > landing + Epsilon) break;
            Vector3 contact = Position(situation, t);
            if (!DoublesRecoveryLesson.IsOurCourt(contact) || contact.y < MinContact
                || contact.y > MaxOverheadContact + Epsilon) continue;
            float distance = Flat(feet, contact);
            if (distance > Reach(contact)) continue;
            withinReach = true;
            float time = TimeAt(situation, t);
            if (time < arrival) continue;
            float margin = time - arrival;
            float front = contact.x - feet.x;
            bool inFront = front >= -0.05f;
            float lateral = Mathf.Abs(contact.z - feet.z);
            // A long forward lunge trades balance for height; only modest lunges pay off.
            float score = Mathf.Min(contact.y, MaxOverheadContact) / MaxOverheadContact
                + (inFront ? (front >= 0.1f ? 0.5f : 0.25f) : -0.5f)
                - Mathf.Max(0f, front - 0.7f) * 0.6f
                - Mathf.Max(0f, lateral - 0.5f) * 0.6f
                - Mathf.Max(0f, ComfortMargin - margin) * 4f;
            if (best == null || score > best.Score)
                best = new Intercept {
                    Feet = feet, Contact = contact, Time = time, Arrival = arrival, Margin = margin,
                    Score = score, Parameter = t, Reachable = true, InFront = inFront, Stretched = lateral > 0.5f
                };
        }
        if (best != null) return best;
        Vector3 landingPoint = Position(situation, landing);
        return new Intercept {
            Feet = feet, Contact = landingPoint, Time = TimeAt(situation, landing), Arrival = arrival, Parameter = landing,
            Miss = withinReach ? MissReason.TooLate
                : feet.x > landingPoint.x + 1f ? MissReason.TooFarForward
                : feet.x < landingPoint.x - 1.5f ? MissReason.TooDeep : MissReason.OffLine
        };
    }

    public static PositionVerdict JudgePosition(Situation situation, Intercept actual)
    {
        if (situation == null) throw new ArgumentNullException(nameof(situation));
        if (actual == null) throw new ArgumentNullException(nameof(actual));
        if (!actual.Reachable) return PositionVerdict.Unreachable;
        Intercept reference = Reference(situation);
        if (!actual.InFront || actual.Contact.y < reference.Contact.y - 0.8f) return PositionVerdict.Passive;
        if (actual.Contact.y < reference.Contact.y - 0.3f || actual.Margin < ComfortMargin) return PositionVerdict.Reasonable;
        return PositionVerdict.Arrived;
    }

    public static Depth ZoneDepth(Vector3 feet) => feet.x > NetZoneDepth ? Depth.Net : feet.x >= RearZoneDepth ? Depth.Mid : Depth.Rear;

    public static Lane ZoneLane(Vector3 feet) => feet.z < -MiddleLaneHalfWidth ? Lane.Right
        : feet.z <= MiddleLaneHalfWidth ? Lane.Middle : Lane.Left;

    public static string ZoneName(Vector3 feet)
    {
        string lane = ZoneLane(feet) == Lane.Right ? "右" : ZoneLane(feet) == Lane.Middle ? "中" : "左";
        string depth = ZoneDepth(feet) == Depth.Net ? "网前" : ZoneDepth(feet) == Depth.Mid ? "中场" : "后场";
        return lane + depth;
    }

    /// <summary>Court-aligned rectangle (X/Z) of the zone containing the feet.</summary>
    public static Rect ZoneRect(Vector3 feet)
    {
        Depth depth = ZoneDepth(feet);
        float xMin = depth == Depth.Net ? NetZoneDepth : depth == Depth.Mid ? RearZoneDepth : -6.7f;
        float xMax = depth == Depth.Net ? 0f : depth == Depth.Mid ? NetZoneDepth : RearZoneDepth;
        Lane lane = ZoneLane(feet);
        float zMin = lane == Lane.Right ? -3.05f : lane == Lane.Middle ? -MiddleLaneHalfWidth : MiddleLaneHalfWidth;
        float zMax = lane == Lane.Right ? -MiddleLaneHalfWidth : lane == Lane.Middle ? MiddleLaneHalfWidth : 3.05f;
        return new Rect(xMin, zMin, xMax - xMin, zMax - zMin);
    }

    public static ContactClass Classify(Intercept intercept)
    {
        if (intercept.Contact.y >= 1.65f) return intercept.InFront ? ContactClass.OverheadActive : ContactClass.OverheadPressed;
        if (intercept.Contact.y >= 1.0f) return intercept.InFront ? ContactClass.Mid : ContactClass.Low;
        return ContactClass.Low;
    }

    public static Shot BestShot(ContactClass contactClass)
    {
        switch (contactClass)
        {
            case ContactClass.OverheadActive: return Shot.Smash;
            case ContactClass.OverheadPressed: return Shot.Clear;
            case ContactClass.Mid: return Shot.Block;
            default: return Shot.Lift;
        }
    }

    /// <summary>0 is the preferred group, 2 is discouraged.</summary>
    public static int Rank(ContactClass contactClass, Shot shot)
    {
        switch (contactClass)
        {
            case ContactClass.OverheadActive: return shot == Shot.Smash || shot == Shot.Drop ? 0 : shot == Shot.Clear ? 1 : 2;
            case ContactClass.OverheadPressed: return shot == Shot.Clear ? 0 : shot == Shot.Drop ? 1 : 2;
            case ContactClass.Mid: return shot == Shot.Block || shot == Shot.Drive ? 0 : shot == Shot.Lift ? 1 : 2;
            default: return shot == Shot.Lift ? 0 : shot == Shot.Block ? 1 : 2;
        }
    }

    public static string ApprovedReason(ContactClass contactClass)
    {
        switch (contactClass)
        {
            case ContactClass.OverheadActive: return "击球点高、在身前，可以主动下压或放短调动对手。";
            case ContactClass.OverheadPressed: return "击球点在身后，这种球先争取恢复时间是合理的选择。";
            case ContactClass.Mid: return "击球点在身前中部，可以继续向网前施压。";
            default: return "击球点低，稳妥回球争取时间是合理的选择。";
        }
    }

    /// <summary>Names the preferred shot when the played one is ranked lower; empty when preferred.</summary>
    public static string ShotAdvice(ContactClass contactClass, Shot shot)
    {
        switch (contactClass)
        {
            case ContactClass.OverheadActive:
                return shot == Shot.Clear ? "更建议杀球或吊球：高远球可行，但会让出高点的进攻机会。" : "";
            case ContactClass.OverheadPressed:
                return shot == Shot.Clear ? "" : "更建议高远球：击球点在身后，"
                    + (shot == Shot.Drop ? "吊球有被抢网的风险，先争取恢复时间。" : "勉强下压容易被反制，先争取恢复时间。");
            case ContactClass.Mid:
                return shot == Shot.Lift ? "挑高球稳妥但偏保守：身前中点可以挡网或平抽，更快向网前施压。" : "";
            default:
                return shot == Shot.Lift ? "" : shot == Shot.Block
                    ? "挡网可行，前提是挡得够低；更稳妥的是挑高球，争取恢复时间。"
                    : "更建议挑高球：低点反抽需要先向上送，容易被拦截。";
        }
    }

    public static string PositionVerdictName(PositionVerdict verdict)
    {
        switch (verdict)
        {
            case PositionVerdict.Arrived: return "到位";
            case PositionVerdict.Reasonable: return "合理";
            case PositionVerdict.Passive: return "被动";
            default: return "接不到";
        }
    }

    public static string MissReasonText(MissReason reason)
    {
        switch (reason)
        {
            case MissReason.TooLate: return "这里能碰到球，但按本关速度，你来不及赶到";
            case MissReason.TooFarForward: return "站得太靠前，球越过头顶后才落到可击高度";
            case MissReason.TooDeep: return "站得太深，球在身前就落地了";
            case MissReason.OffLine: return "站位偏离了球的飞行路线";
            default: return "";
        }
    }

    /// <summary>One sentence on what happened, one on what would be better.</summary>
    public static string PositionSummary(Situation situation, Intercept actual)
    {
        if (situation == null) throw new ArgumentNullException(nameof(situation));
        if (actual == null) throw new ArgumentNullException(nameof(actual));
        Intercept reference = Reference(situation);
        string zone = ZoneName(reference.Feet);
        string ideal = "在" + zone + "提前到位，在约 " + reference.Contact.y.ToString("0.0") + " 米的高点、身前接球";
        if (!actual.Reachable) return MissReasonText(actual.Miss) + "。最佳区域是" + zone + "，" + ideal + "。";
        string fact = "你在" + ZoneName(actual.Feet) + "接球，击球点高 " + actual.Contact.y.ToString("0.0") + " 米";
        PositionVerdict verdict = JudgePosition(situation, actual);
        if (verdict == PositionVerdict.Passive)
        {
            string cause = !actual.InFront ? "，落在了身后" : "，球已经掉得较低";
            return fact + cause + (actual.Stretched ? "，需要伸拍够球" : "") + "。"
                + (reference.Reachable ? "建议" + ideal + "。" : "按本关速度来不及赶到" + zone + "，先在身前把球接住，再靠回球争取时间。");
        }
        // "Plenty of time" would misdescribe a smash defence with a third of a second to spare.
        string time = actual.Margin < ComfortMargin ? "，到位时间很紧"
            : actual.Margin < reference.Margin - 0.05f ? "，到位时间比理想取位紧一些" : "";
        if (verdict == PositionVerdict.Reasonable)
            return fact + time + "。" + (reference.Reachable ? ideal + "会更主动。" : "先在身前接住，再靠回球争取时间。");
        bool sameZone = ZoneName(actual.Feet) == zone;
        return fact + time + "。" + (sameZone ? "这是本球的最佳取位区域。" : "本球更常见的取位区域是" + zone + "，你的击球点同样理想。");
    }

    /// <summary>The same rally with the contact and feet the player actually reached.</summary>
    public static Situation Derive(Situation source, Intercept actual)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (actual == null || !actual.Reachable) throw new ArgumentException("A reachable intercept is required.", nameof(actual));
        ContactClass contactClass = Classify(actual);
        bool overhead = contactClass == ContactClass.OverheadActive || contactClass == ContactClass.OverheadPressed;
        return new Situation {
            Index = !overhead ? 2 : contactClass == ContactClass.OverheadPressed ? 1 : 0,
            Title = source.Title, Context = source.Context,
            Observation = !overhead ? "来球低于可下压的高度，先比较挑高、挡网与平抽。"
                : contactClass == ContactClass.OverheadPressed ? "击球点落在身后，先争取恢复时间。"
                : "来球在身前高处，有条件主动下压。",
            IncomingStart = source.IncomingStart, Contact = actual.Contact, PlayerStart = actual.Feet,
            PartnerStart = source.PartnerStart, OpponentAStart = source.OpponentAStart, OpponentBStart = source.OpponentBStart,
            IncomingLift = source.IncomingLift, IncomingDuration = actual.Time, IncomingDeceleration = source.IncomingDeceleration,
            Options = !overhead ? new[] { Shot.Lift, Shot.Block, Shot.Drive } : new[] { Shot.Clear, Shot.Drop, Shot.Smash }
        };
    }

    public static float Arrival(Vector3 from, Vector3 to) =>
        DoublesRallyModel.ReactionDelay + Flat(from, to) / DoublesRallyModel.MoveSpeed;

    static float Reach(Vector3 contact) => contact.y < 1.4f ? 1.25f : 0.9f;
    static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
}
