using System;
using UnityEngine;
using Analysis = DoublesAnalysisLesson;
using Shot = DoublesSituationLesson.Shot;

// Standalone geometry checks; Run also integrates with the Unity smoke runner.
public static class AnalysisGeometryChecks
{
    static int checks, openings, branches;
    static Action<bool, string> externalCheck;
    const float Epsilon = 0.001f;
    static void Check(bool ok, string message)
    {
        checks++;
        if (externalCheck != null) externalCheck(ok, message);
        if (!ok) throw new Exception(message);
    }
    static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < Epsilon;
    static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    static void Motion(Analysis.MotionInfo motion)
    {
        Check(motion != null && !string.IsNullOrWhiteSpace(motion.Name), "Motion name");
        Check(!string.IsNullOrWhiteSpace(motion.Preparation) && !string.IsNullOrWhiteSpace(motion.Contact)
            && !string.IsNullOrWhiteSpace(motion.Recovery) && !string.IsNullOrWhiteSpace(motion.SourceId), "Motion stages and source");
    }

    static void Validate(DoublesSituationLesson.Situation situation, Shot shot, Analysis.Direction direction,
        Analysis.Lesson lesson, bool serve, int depth)
    {
        var response = Analysis.Evaluate(situation, shot, direction, serve);
        Check(response.Feasible, "Available option must be feasible");
        Check(response.FlightTime > 0f && response.Landing.x > 0f && response.Landing.x <= 6.7f
            && Mathf.Abs(response.Landing.z) <= 3.05f, "Outgoing destination and time");
        float net = -situation.Contact.x / (response.Landing.x - situation.Contact.x);
        Check(DoublesRecoveryLesson.Arc(situation.Contact, response.Landing, response.ArcLift, net).y >= 1.629f, "Outgoing net clearance");
        if (serve)
        {
            Check(shot == Shot.ShortServe && situation.PlayerStart.x < -1.98f, "Server stays behind service line");
            Check(response.Landing.x >= 1.98f && response.Landing.x <= 5.94f
                && response.Landing.z * situation.PlayerStart.z < 0f, "Diagonal doubles short serve destination");
        }
        Motion(Analysis.GetMotion(situation, shot, serve));
        var exchange = Analysis.BuildExchange(situation, response, situation.PlayerStart, lesson, serve);
        Check(Near(DoublesRecoveryLesson.Arc(situation.Contact, response.Landing, response.ArcLift,
            exchange.OutgoingFraction), exchange.OpponentContact), "Continuous opponent contact");
        Check(exchange.TimeToOpponent > 0f && exchange.TimeToOpponent <= response.FlightTime, "Intercept timing");
        Check(DoublesRecoveryLesson.IsOurCourt(exchange.PartnerPosition)
            && DoublesRecoveryLesson.IsOurCourt(exchange.RecommendedPosition), "Formation inside our half");
        if (lesson == Analysis.Lesson.CoverPartner)
            Check(Flat(situation.PartnerStart, exchange.PartnerPosition) <= DoublesRallyModel.MoveSpeed
                * Mathf.Max(0f, exchange.TimeToOpponent - DoublesRallyModel.ReactionDelay) + Epsilon, "Partner recovery time bound");
        foreach (var style in (Analysis.OpponentStyle[])Enum.GetValues(typeof(Analysis.OpponentStyle)))
        for (int seed = 0; seed < 20; seed++)
        {
            var selected = Analysis.SelectReturn(exchange, style, seed);
            Check(object.ReferenceEquals(selected, Analysis.SelectReturn(exchange, style, seed)), "Stable branch seed");
            Check(Array.IndexOf(exchange.Routes, selected) >= 0, "Style selects an available return");
        }
        foreach (var route in exchange.Routes)
        {
            branches++;
            Check(route.Duration > 0f && Near(route.Start, exchange.OpponentContact), "Return timing and continuity");
            Check(DoublesRecoveryLesson.IsOurCourt(route.Contact) && DoublesRecoveryLesson.IsOurCourt(route.ReceivePosition), "Return in court");
            Check(Near(DoublesRallyModel.Position(route, 0f), route.Start)
                && Near(DoublesRallyModel.Position(route, 1f), route.Contact), "Return endpoints");
            net = -route.Start.x / (route.Contact.x - route.Start.x);
            Check(DoublesRallyModel.Position(route, net).y >= 1.629f, "Return net clearance");
            var report = Analysis.Assess(exchange, route, exchange.RecommendedPosition);
            Check(report.NeededTime >= 0f && report.AvailableTime >= 0f, "Finite time estimates");
            Check(!string.IsNullOrWhiteSpace(report.Consequence) && !string.IsNullOrWhiteSpace(report.Instruction), "Two sentence feedback");
            Check(!string.IsNullOrWhiteSpace(report.SourceId) && !string.IsNullOrWhiteSpace(report.ReturnType), "Return teaching source and type");
            Check(!report.Consequence.Contains("\n") && !report.Instruction.Contains("\n"), "Compact return teaching");
            Check(Analysis.Assess(exchange, route, exchange.PartnerPosition).PartnerConflict, "Partner conflict advisory");
            Motion(report.Motion);
            var next = DoublesRallyModel.NextSituation(route, route.ReceivePosition, exchange.PartnerPosition,
                exchange.OpponentPosition, new Vector3(3f, .13f, 1f));
            Check(Near(next.Contact, route.Contact) && Near(next.PlayerStart, route.ReceivePosition), "Next contact and feet retained");
            Check(!Analysis.Evaluate(next, Shot.ShortServe, direction, false).Feasible, "No mid-rally service");
            if (depth == 0)
                foreach (var nextShot in next.Options) Validate(next, nextShot, direction, lesson, false, 1);
        }
    }

    static void HandlingLevels()
    {
        var route = new DoublesRallyModel.ReturnRoute { Start = new Vector3(4f, 2.2f, 0f),
            Contact = new Vector3(-2f, .9f, 0f), ReceivePosition = new Vector3(-2.45f, .13f, .15f), Duration = .5f };
        var exchange = new DoublesRallyModel.Exchange { RecoveryStart = route.ReceivePosition,
            TimeToOpponent = 10f, PartnerPosition = new Vector3(-4f, .13f, 2f) };
        Check(Analysis.Assess(exchange, route, new Vector3(-2f, .13f, 0f)).Level == Analysis.Handling.Active, "Active handling");
        Check(Analysis.Assess(exchange, route, new Vector3(-3.5f, .13f, 0f)).Level == Analysis.Handling.Limited, "Extended reach handling");
        var hard = Analysis.Assess(exchange, route, new Vector3(-6.5f, .13f, -2.8f));
        Check(hard.Level == Analysis.Handling.Difficult && !string.IsNullOrWhiteSpace(hard.Instruction), "Difficult remains an analysis report");
        Check(Analysis.Assess(exchange, route, new Vector3(-2f, .13f, .65f)).Level != Analysis.Handling.Difficult, "Multiple usable positions");
        bool rejected = false;
        try { Analysis.Assess(exchange, route, new Vector3(float.NaN, 0f, 0f)); }
        catch (ArgumentException) { rejected = true; }
        Check(rejected, "Nonfinite input rejected");
    }

    static void StylePreferences()
    {
        var s = Analysis.GetOpening(Analysis.Lesson.ChangeLine);
        var response = Analysis.Evaluate(s, Shot.Clear, Analysis.Direction.Straight, false);
        var exchange = Analysis.BuildExchange(s, response, s.PlayerStart, Analysis.Lesson.ChangeLine, false);
        int smash = 0, net = 0, drop = 0;
        for (int seed = 0; seed < 500; seed++)
        {
            if (Analysis.SelectReturn(exchange, Analysis.OpponentStyle.Smash, seed) == exchange.Routes[0]) smash++;
            if (Analysis.SelectReturn(exchange, Analysis.OpponentStyle.Net, seed) == exchange.Routes[1]) net++;
            if (Analysis.SelectReturn(exchange, Analysis.OpponentStyle.Drop, seed) == exchange.Routes[1]) drop++;
        }
        Check(smash > 300 && net > 250 && drop > 300, "Conditional style preferences visible over fixed seeds");
        Check(!Near(Analysis.Evaluate(s, Shot.Clear, Analysis.Direction.Straight, false).Landing,
            Analysis.Evaluate(s, Shot.Clear, Analysis.Direction.Cross, false).Landing), "Directions alter geometry");
    }

    public static void Run(Action<bool, string> check)
    {
        checks = openings = branches = 0;
        externalCheck = check;
        foreach (var lesson in (Analysis.Lesson[])Enum.GetValues(typeof(Analysis.Lesson)))
        {
            var situation = Analysis.GetOpening(lesson);
            Check(!object.ReferenceEquals(situation, Analysis.GetOpening(lesson)), "Opening returns fresh state");
            bool serve = Analysis.IsServe(lesson, 1);
            Check(!Analysis.IsServe(lesson, 2), "Serve only on opening");
            foreach (var shot in situation.Options)
            foreach (var direction in (Analysis.Direction[])Enum.GetValues(typeof(Analysis.Direction)))
            {
                if (serve && direction != Analysis.Direction.Cross) continue;
                openings++;
                Validate(situation, shot, direction, lesson, serve, 0);
            }
        }
        HandlingLevels();
        StylePreferences();
        Check(openings == 37, "37 opening combinations");
        Console.WriteLine("ANALYSIS GEOMETRY PASSED: " + checks + " checks; openings=" + openings + "; return branches=" + branches);
        externalCheck = null;
    }

    public static void Main() => Run(null);
}
