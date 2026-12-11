using UnityEngine;
using Situation = DoublesSituationLesson.Situation;
using Response = DoublesSituationLesson.Response;
using Shot = DoublesSituationLesson.Shot;

/// <summary>
/// Deterministic teaching scenarios, not calibrated shuttle physics or an opponent AI.
/// Formation principles have a source ID; route coordinates, speed, reach, reaction
/// delay and the minimax search are transparent GAME assumptions, not source claims.
/// Local X is court length (+X toward opponents), Z is width, Y is height.
/// </summary>
public static class DoublesRallyModel
{
    public const float MoveSpeed = 3f;
    public const float ReactionDelay = 0.18f;
    public const float RacketReach = 0.7f;
    public const string FormationSource = "BWF-L1-DOUBLES";
    const float Floor = DoublesRecoveryLesson.Floor;
    const float NetClearance = 1.63f;

    public sealed class ReturnRoute
    {
        public string Name, SourceId;
        public Vector3 Start, Contact, ReceivePosition;
        public float Lift, Duration;
    }

    public sealed class Exchange
    {
        public Vector3 OpponentContact, OpponentPosition, PartnerPosition, RecommendedPosition;
        public Vector3 RecoveryStart;
        public float OutgoingFraction, TimeToOpponent, RecoveryTravelTime;
        public bool OpponentIsA;
        public ReturnRoute[] Routes;
        public string Consequence, Instruction, SourceId;
    }

    public sealed class PositionReport
    {
        public Vector3 RecommendedPosition;
        public float DistanceToRecommended, RequiredDistance, AvailableTime, RequiredTime, TimeMargin;
        public float RecoveryTime, RecoveryMargin;
        public bool Reachable, OverlapsPartner;
        public ReturnRoute Route;
        public string Consequence, Instruction;
    }

    public static Exchange Build(Situation situation, Response response, Vector3 player)
    {
        if (situation == null || response == null || !response.Feasible)
            throw new System.ArgumentException("A situation and feasible response are required.");

        bool lifted = response.Shot == Shot.Clear || response.Shot == Shot.Lift;
        bool frontRole = response.Shot == Shot.Block;
        bool defending = lifted || situation.Index == 1 || response.Shot == Shot.Drive;
        float side = player.z <= 0f ? -1f : 1f;
        float targetHeight = lifted ? 2.2f : response.Shot == Shot.Drive ? 1.35f : 0.9f;
        float bestFraction = 0.92f;
        float bestError = float.PositiveInfinity;
        // Intercept the outgoing curve rather than teleporting from its landing point.
        for (int i = 0; i <= 74; i++)
        {
            float t = 0.55f + i * 0.005f;
            Vector3 p = DoublesRecoveryLesson.Arc(situation.Contact, response.Landing, response.ArcLift, t);
            if (p.x < 0.3f || p.y < 0.65f || p.y > 2.3f) continue;
            float error = Mathf.Abs(p.y - targetHeight);
            if (error < bestError) { bestError = error; bestFraction = t; }
        }
        Vector3 opponentContact = DoublesRecoveryLesson.Arc(situation.Contact, response.Landing, response.ArcLift, bestFraction);
        Vector3 opponent = new Vector3(Mathf.Clamp(opponentContact.x + 0.35f, 0.5f, 6.45f), Floor,
            Mathf.Clamp(opponentContact.z + 0.15f, -2.7f, 2.7f));
        // Shift the shared formation toward the current line of play.
        float lineShift = Mathf.Clamp(opponentContact.z * 0.18f, -0.4f, 0.4f);
        Vector3 partner;
        Rect role;
        if (frontRole)
        {
            partner = new Vector3(-4.05f, Floor, Mathf.Clamp(lineShift - side * 0.35f, -1.2f, 1.2f));
            role = new Rect(-2.85f, -2.65f, 2.25f, 5.3f);
        }
        else if (defending)
        {
            partner = new Vector3(Mathf.Clamp(response.Partner.x, -4.1f, -2.7f), Floor,
                Mathf.Clamp(-side * 1.35f + lineShift, -2.2f, 2.2f));
            role = new Rect(-5.8f, side < 0f ? -2.65f : 0.15f, 4.65f, 2.5f);
        }
        else
        {
            partner = new Vector3(-1.3f, Floor, Mathf.Clamp(opponentContact.z * 0.65f, -1.8f, 1.8f));
            role = new Rect(-6.15f, -2.65f, 3.6f, 5.3f);
        }

        ReturnRoute[] routes;
        float lane = Mathf.Clamp(side * 1.5f + lineShift, -2.2f, 2.2f);
        if (frontRole)
        {
            routes = new[] {
                Route("直线网前球", opponentContact, new Vector3(-1.15f, 0.9f, lane), 0.35f, 0.9f),
                Route("中路推球", opponentContact, new Vector3(-2.2f, 1.1f, lineShift), 0.2f, 0.85f),
                Route("斜线网前球", opponentContact, new Vector3(-1.35f, 0.85f, -lane * 0.75f), 0.5f, 1.15f)
            };
        }
        else if (defending)
        {
            routes = new[] {
                Route(lifted ? "直线下压" : "本侧快推", opponentContact,
                    new Vector3(-3.5f, 0.85f, lane), lifted ? 0f : 0.12f, lifted ? 0.66f : 0.8f),
                Route("本侧网前球", opponentContact, new Vector3(-1.25f, 0.85f, lane * 0.85f), 0.6f, 1.2f),
                Route("本侧后场球", opponentContact, new Vector3(-5.55f, 2.6f, lane + side * 0.25f), 2.7f, 1.9f)
            };
        }
        else
        {
            routes = new[] {
                Route("直线挑后场", opponentContact, new Vector3(-5.4f, 2.7f, lane), 2.8f, 1.9f),
                Route("斜线挑后场", opponentContact, new Vector3(-5.2f, 2.6f, -lane * 0.9f), 2.8f, 2.1f),
                Route("中场平挡", opponentContact, new Vector3(-3.2f, 1.15f, lane * 0.6f), 0.25f, 0.9f)
            };
        }
        var exchange = new Exchange {
            OpponentContact = opponentContact, OpponentPosition = opponent,
            OpponentIsA = Distance(situation.OpponentAStart, opponent) <= Distance(situation.OpponentBStart, opponent),
            PartnerPosition = partner, Routes = routes,
            OutgoingFraction = bestFraction, TimeToOpponent = response.FlightTime * bestFraction,
            RecoveryStart = FloorPoint(player), SourceId = FormationSource,
            Consequence = frontRole ? "这拍挡网后，对方可能回网前或推向中路。"
                : defending ? "对方可能下压或变短，你需要兼顾本侧前后场。"
                : "对方可能挑后场或平挡，搭档接管网前。",
            Instruction = frontRole ? "跟进前场并留出启动空间，让搭档补后场。"
                : defending ? "与搭档分守两侧，回位后准备向前或向后启动。"
                : "留在中后场覆盖挑球，不要和搭档一起压网。"
        };
        exchange.RecommendedPosition = FindRecovery(exchange, role);
        exchange.RecoveryTravelTime = Distance(exchange.RecoveryStart, exchange.RecommendedPosition) / MoveSpeed;
        return exchange;
    }

    static ReturnRoute Route(string name, Vector3 start, Vector3 contact, float lift, float duration)
    {
        contact.x = Mathf.Clamp(contact.x, -6f, -0.6f);
        contact.z = Mathf.Clamp(contact.z, -2.55f, 2.55f);
        float swingOffset = contact.z <= 0f ? 0.15f : -0.15f;
        return new ReturnRoute {
            Name = name, Start = start, Contact = contact,
            ReceivePosition = new Vector3(Mathf.Clamp(contact.x - 0.45f, -6.45f, -0.5f), Floor,
                Mathf.Clamp(contact.z + swingOffset, -2.7f, 2.7f)),
            Lift = SafeLift(start, contact, lift), Duration = Mathf.Max(0.4f, duration),
            SourceId = FormationSource
        };
    }

    /// <summary>Enforces net clearance for the educational parabola, not an aerodynamic fit.</summary>
    public static float SafeLift(Vector3 start, Vector3 end, float lift)
    {
        float span = end.x - start.x;
        if (Mathf.Abs(span) < 0.001f) return Mathf.Max(0f, lift);
        float t = -start.x / span;
        if (t <= 0f || t >= 1f) return Mathf.Max(0f, lift);
        float linearHeight = Mathf.Lerp(start.y, end.y, t);
        float needed = (NetClearance - linearHeight) / (4f * t * (1f - t));
        return Mathf.Max(0f, Mathf.Max(lift, needed));
    }

    static Vector3 FindRecovery(Exchange exchange, Rect role)
    {
        Vector3 best = FloorPoint(exchange.RecoveryStart);
        float bestCost = float.PositiveInfinity;
        Search(exchange, role, role, 0.25f, ref best, ref bestCost);
        Rect fine = new Rect(best.x - 0.3f, best.z - 0.3f, 0.6f, 0.6f);
        Search(exchange, role, fine, 0.05f, ref best, ref bestCost);
        return best;
    }

    static void Search(Exchange exchange, Rect role, Rect search, float step, ref Vector3 best, ref float bestCost)
    {
        for (float x = Mathf.Max(role.xMin, search.xMin); x <= Mathf.Min(role.xMax, search.xMax) + 0.001f; x += step)
        for (float z = Mathf.Max(role.yMin, search.yMin); z <= Mathf.Min(role.yMax, search.yMax) + 0.001f; z += step)
        {
            Vector3 candidate = new Vector3(x, Floor, z);
            if (Distance(candidate, exchange.PartnerPosition) < 1f) continue;
            float worst = float.NegativeInfinity;
            float total = 0f;
            foreach (ReturnRoute route in exchange.Routes)
            {
                float travel = RequiredTime(candidate, route);
                worst = Mathf.Max(worst, travel - route.Duration);
                total += travel;
            }
            float recovery = Distance(exchange.RecoveryStart, candidate) / MoveSpeed;
            // A distant ideal base is less useful if this outgoing shot gives no time to reach it.
            float cost = worst + Mathf.Max(0f, recovery - exchange.TimeToOpponent) + 0.015f * total + 0.01f * recovery;
            if (cost < bestCost) { bestCost = cost; best = candidate; }
        }
    }

    public static PositionReport Assess(Exchange exchange, Vector3 position)
    {
        if (exchange == null || exchange.Routes == null || exchange.Routes.Length == 0)
            throw new System.ArgumentException("An exchange with return routes is required.");
        position = FloorPoint(position);
        ReturnRoute selected = exchange.Routes[0];
        float leastMargin = float.PositiveInfinity;
        foreach (ReturnRoute route in exchange.Routes)
        {
            float margin = route.Duration - RequiredTime(position, route);
            if (margin < leastMargin) { leastMargin = margin; selected = route; }
        }
        float requiredDistance = Mathf.Max(0f, Distance(position, selected.ReceivePosition) - RacketReach);
        bool overlap = Distance(position, exchange.PartnerPosition) < 1f;
        bool inCourt = DoublesRecoveryLesson.IsOurCourt(position);
        float recovery = Distance(exchange.RecoveryStart, position) / MoveSpeed;
        var report = new PositionReport {
            RecommendedPosition = exchange.RecommendedPosition,
            DistanceToRecommended = Distance(position, exchange.RecommendedPosition),
            RequiredDistance = requiredDistance, AvailableTime = selected.Duration,
            RequiredTime = requiredDistance / MoveSpeed + ReactionDelay, TimeMargin = leastMargin,
            Reachable = inCourt && !overlap && leastMargin >= 0f, OverlapsPartner = overlap, Route = selected,
            RecoveryTime = recovery, RecoveryMargin = exchange.TimeToOpponent - recovery
        };
        report.Consequence = !inCourt ? "站到场外会丢掉本侧覆盖。"
            : overlap ? "你与搭档靠得太近，另一侧容易出现空档。"
            : report.RecoveryMargin < -0.05f ? "按本关速度，你会晚约 " + (-report.RecoveryMargin).ToString("0.0") + " 秒回到此处。"
            : leastMargin < 0f ? "对方若回" + selected.Name + "，按本关速度你会慢约 " + (-leastMargin).ToString("0.0") + " 秒。"
            : "对方若回" + selected.Name + "，按本关速度尚有约 " + leastMargin.ToString("0.0") + " 秒余量。";
        report.Instruction = Correction(position, exchange.RecommendedPosition);
        return report;
    }

    static string Correction(Vector3 position, Vector3 target)
    {
        Vector3 difference = target - position;
        if (new Vector2(difference.x, difference.z).magnitude < 0.3f)
            return "保持这个回位点，看到对方出拍再向来球启动。";
        string length = Mathf.Abs(difference.x) < 0.15f ? "" : (difference.x > 0f ? "向前 " : "向后 ") + Mathf.Abs(difference.x).ToString("0.0") + " 米";
        string width = Mathf.Abs(difference.z) < 0.15f ? "" : (difference.z > 0f ? "向左 " : "向右 ") + Mathf.Abs(difference.z).ToString("0.0") + " 米";
        return length + (length.Length > 0 && width.Length > 0 ? "、" : "") + width + "，再准备接下一拍。";
    }

    static float RequiredTime(Vector3 position, ReturnRoute route) =>
        Mathf.Max(0f, Distance(position, route.ReceivePosition) - RacketReach) / MoveSpeed + ReactionDelay;

    public static Vector3 Position(ReturnRoute route, float t) =>
        DoublesRecoveryLesson.Arc(route.Start, route.Contact, route.Lift, t);

    public static Situation NextSituation(ReturnRoute route, Vector3 player, Vector3 partner, Vector3 opponentA, Vector3 opponentB)
    {
        if (route == null) throw new System.ArgumentNullException(nameof(route));
        bool low = route.Contact.y < 1.65f;
        bool pressured = route.Contact.x < player.x + 0.15f || route.Duration < 1.05f;
        return new Situation {
            Index = low ? 2 : pressured ? 1 : 0, Title = "连续回合 · " + route.Name,
            Context = "保留上一拍的真实站位继续判断。",
            Observation = low ? "来球低于网口，强行下压容易失误。"
                : pressured ? "来球压到身体后侧或时间紧，强行下压风险高。"
                : "来球在身前高处，有条件主动下压。",
            IncomingStart = route.Start, Contact = route.Contact,
            IncomingLift = route.Lift, IncomingDuration = route.Duration, IncomingDeceleration = 0f,
            PlayerStart = FloorPoint(player), PartnerStart = FloorPoint(partner),
            OpponentAStart = FloorPoint(opponentA), OpponentBStart = FloorPoint(opponentB),
            Options = low ? new[] { Shot.Lift, Shot.Block, Shot.Drive } : new[] { Shot.Clear, Shot.Drop, Shot.Smash }
        };
    }

    public static Response EvaluateNext(Situation situation, Shot shot)
    {
        if (situation == null) throw new System.ArgumentNullException(nameof(situation));
        Response response = DoublesSituationLesson.Evaluate(situation, shot);
        if (!response.Feasible) return response;
        float lane = Mathf.Clamp(situation.Contact.z, -2.4f, 2.4f);
        // Continue from this contact and this side, rather than an original drill's contact.
        response.Landing.z = lane;
        response.ArcLift = SafeLift(situation.Contact, response.Landing, response.ArcLift);
        float side = situation.PlayerStart.z <= 0f ? -1f : 1f;
        bool defensive = shot == Shot.Clear || shot == Shot.Lift || shot == Shot.Drive || situation.Index == 1;
        response.Partner = shot == Shot.Block
            ? new Vector3(-4.05f, Floor, -side * 0.35f)
            : defensive ? new Vector3(-3.45f, Floor, -side * 1.35f)
            : new Vector3(-1.3f, Floor, lane * 0.65f);
        response.ShotReason = shot == Shot.Clear || shot == Shot.Lift
            ? "回球送高后，对方可能继续下压。"
            : shot == Shot.Block ? "挡网够低时，对方需要从低点起球。"
            : situation.Index == 1 ? "受压时卸力回球，可为恢复平衡争取时间。"
            : shot == Shot.Drive ? "回球节奏快，对方也可能快速拦回。"
            : "这拍有机会迫使对方从低处回球。";
        response.RecoveryReason = shot == Shot.Block
            ? "看对方触球高度跟进，交给搭档补后场。"
            : defensive ? "向本侧中后场回收，与搭档分守两侧。"
            : "向中后场回收，让搭档接管网前。";
        return response;
    }

    static Vector3 FloorPoint(Vector3 point) => new Vector3(point.x, Floor, point.z);
    static float Distance(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
}
