using System;
using UnityEngine;
using Analysis = DoublesAnalysisLesson;
using Shot = DoublesSituationLesson.Shot;
using Intercept = DoublesInterceptModel.Intercept;

// Standalone checks for the intercept model; Run also integrates with a Unity smoke runner.
public static class InterceptModelChecks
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
    static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    static string Feet(Vector3 v) => "(" + v.x.ToString("0.00") + ", " + v.z.ToString("0.00") + ")";
    static string Point(Vector3 v) => "(" + v.x.ToString("0.00") + ", " + v.y.ToString("0.00") + ", " + v.z.ToString("0.00") + ")";

    static void ValidateSituation(DoublesSituationLesson.Situation situation, bool verbose, string label)
    {
        if (situation.IncomingDuration <= 0f) return;
        openings++;
        Intercept reference = DoublesInterceptModel.Reference(situation);
        Check(reference.Reachable, label + ": reference reachable in time");
        Intercept atReference = DoublesInterceptModel.Resolve(situation, reference.Feet);
        Check(atReference.Reachable, label + ": reference feet reach the shuttle");
        // A contact at least as high and as early as the authored one counts as the same intercept.
        Check(atReference.Reachable && Flat(atReference.Contact, situation.Contact) <= 0.8f
            && atReference.Contact.y >= situation.Contact.y - Epsilon,
            label + ": reference feet meet the authored contact " + Point(atReference.Contact) + " vs " + Point(situation.Contact));
        Check(DoublesInterceptModel.JudgePosition(situation, atReference) == DoublesInterceptModel.PositionVerdict.Arrived,
            label + ": reference feet judged arrived");
        if (verbose)
        {
            Console.WriteLine("OPENING " + label);
            Console.WriteLine("  flight " + situation.IncomingDuration.ToString("0.00") + " s; lands at "
                + Point(DoublesInterceptModel.Position(situation, DoublesInterceptModel.LandingT(situation))));
            Console.WriteLine("  reference feet " + Feet(reference.Feet) + " (" + DoublesInterceptModel.ZoneName(reference.Feet)
                + "), contact " + Point(situation.Contact) + ", margin " + reference.Margin.ToString("0.00"));
            Intercept start = DoublesInterceptModel.Resolve(situation, situation.PlayerStart);
            Console.WriteLine("  start feet " + Feet(situation.PlayerStart) + " -> "
                + (start.Reachable ? Point(start.Contact) + " margin " + start.Margin.ToString("0.00") + " " + DoublesInterceptModel.JudgePosition(situation, start) : "UNREACHABLE " + start.Miss));
            Console.WriteLine("  summary(start): " + DoublesInterceptModel.PositionSummary(situation, start));
        }
        foreach (var shot in situation.Options)
        foreach (var direction in (Analysis.Direction[])Enum.GetValues(typeof(Analysis.Direction)))
        {
            var response = Analysis.Evaluate(situation, shot, direction, false);
            if (!response.Feasible) continue;
            var exchange = Analysis.BuildExchange(situation, response, situation.PlayerStart, Analysis.Lesson.ChangeLine, false);
            foreach (var route in exchange.Routes)
            {
                branches++;
                var next = DoublesRallyModel.NextSituation(route, exchange.RecommendedPosition, exchange.PartnerPosition,
                    exchange.OpponentPosition, situation.OpponentAStart);
                Intercept nextReference = DoublesInterceptModel.Reference(next);
                Check(nextReference.Reachable, label + " branch: reference reachable in time");
                Intercept nextAtReference = DoublesInterceptModel.Resolve(next, nextReference.Feet);
                Check(nextAtReference.Reachable && Flat(nextAtReference.Contact, next.Contact) <= 0.8f
                    && nextAtReference.Contact.y >= next.Contact.y - Epsilon,
                    label + " branch: reference feet meet the route contact " + Point(nextAtReference.Contact) + " vs "
                    + Point(next.Contact) + " start " + Feet(next.PlayerStart) + " duration " + next.IncomingDuration.ToString("0.00")
                    + " " + next.Title);
                ValidateDerived(next, nextAtReference, label + " branch(reference)");
                Intercept fromBase = DoublesInterceptModel.Resolve(next, next.PlayerStart);
                if (fromBase.Reachable) ValidateDerived(next, fromBase, label + " branch(base)");
            }
        }
    }

    static void ValidateDerived(DoublesSituationLesson.Situation next, Intercept actual, string label)
    {
        var derived = DoublesInterceptModel.Derive(next, actual);
        Check(!object.ReferenceEquals(derived, next) && Flat(derived.Contact, actual.Contact) < Epsilon && derived.Contact.y == actual.Contact.y,
            label + ": derived situation keeps the actual contact");
        foreach (var shot in derived.Options)
        {
            var response = Analysis.Evaluate(derived, shot, Analysis.Direction.Straight, false);
            Check(response.Feasible, label + ": option stays feasible at the actual contact");
            float net = -derived.Contact.x / (response.Landing.x - derived.Contact.x);
            Check(net > 0f && net < 1f && DoublesRecoveryLesson.Arc(derived.Contact, response.Landing, response.ArcLift, net).y >= 1.629f,
                label + ": outgoing net clearance from the actual contact");
        }
    }

    static void Zones()
    {
        float area = 0f;
        foreach (var depth in (DoublesInterceptModel.Depth[])Enum.GetValues(typeof(DoublesInterceptModel.Depth)))
        foreach (var lane in (DoublesInterceptModel.Lane[])Enum.GetValues(typeof(DoublesInterceptModel.Lane)))
        {
            Vector3 feet = new Vector3(depth == DoublesInterceptModel.Depth.Net ? -1f : depth == DoublesInterceptModel.Depth.Mid ? -3f : -5f,
                0.13f, lane == DoublesInterceptModel.Lane.Right ? -2f : lane == DoublesInterceptModel.Lane.Middle ? 0f : 2f);
            Rect zone = DoublesInterceptModel.ZoneRect(feet);
            Check(zone.Contains(new Vector2(feet.x, feet.z)), "Zone contains its feet");
            Check(DoublesInterceptModel.ZoneName(feet) == (lane == DoublesInterceptModel.Lane.Right ? "右" : lane == DoublesInterceptModel.Lane.Middle ? "中" : "左")
                + (depth == DoublesInterceptModel.Depth.Net ? "网前" : depth == DoublesInterceptModel.Depth.Mid ? "中场" : "后场"), "Zone name");
            area += zone.width * zone.height;
        }
        Check(Mathf.Abs(area - 6.7f * 6.1f) < Epsilon, "Nine zones tile our half");
        foreach (var contactClass in (DoublesInterceptModel.ContactClass[])Enum.GetValues(typeof(DoublesInterceptModel.ContactClass)))
        {
            Check(DoublesInterceptModel.Rank(contactClass, DoublesInterceptModel.BestShot(contactClass)) == 0, "Best shot ranks first");
            Check(DoublesInterceptModel.ShotAdvice(contactClass, DoublesInterceptModel.BestShot(contactClass)) == "", "Best shot needs no correction");
            Check(DoublesInterceptModel.ApprovedReason(contactClass).Length > 0, "Approved reason exists");
        }
    }

    static void TeachingExample()
    {
        var situation = Analysis.GetOpening(Analysis.Lesson.ChangeLine);
        Intercept deep = DoublesInterceptModel.Resolve(situation, new Vector3(-5.9f, 0.13f, -1.5f));
        Check(deep.Reachable && deep.Contact.y < 1.5f
            && DoublesInterceptModel.JudgePosition(situation, deep) == DoublesInterceptModel.PositionVerdict.Passive,
            "Too deep is passive");
        Intercept forward = DoublesInterceptModel.Resolve(situation, new Vector3(-1f, 0.13f, -1.5f));
        Check(!forward.Reachable && forward.Miss == DoublesInterceptModel.MissReason.TooFarForward, "Too far forward cannot reach");
        Check(DoublesInterceptModel.Resolve(situation, situation.PlayerStart).Score
            == DoublesInterceptModel.Resolve(situation, situation.PlayerStart).Score, "Resolve is deterministic");
        Intercept behind = DoublesInterceptModel.Resolve(situation, new Vector3(-3.3f, 0.13f, -1.5f));
        Check(behind.Reachable && !behind.InFront, "Standing in front of the drop takes it behind");
        Check(DoublesInterceptModel.PositionSummary(situation, behind).Contains("身后"), "Summary names the behind contact");
        foreach (var verdict in (DoublesInterceptModel.PositionVerdict[])Enum.GetValues(typeof(DoublesInterceptModel.PositionVerdict)))
            Check(DoublesInterceptModel.PositionVerdictName(verdict).Length > 0, "Verdict name");
        Intercept atActive = DoublesInterceptModel.Resolve(situation, situation.PlayerStart);
        Check(!DoublesInterceptModel.PositionSummary(situation, atActive).Contains("时间充裕"), "No absolute claim of spare time");
        DoublesSituationLesson.Situation smashed = Analysis.GetOpening(Analysis.Lesson.DefenseTransition);
        Intercept smashActual = DoublesInterceptModel.Resolve(smashed, smashed.PlayerStart);
        Check(DoublesInterceptModel.Classify(smashActual) == DoublesInterceptModel.ContactClass.Low, "Smash defence is a low contact");
        Check(DoublesInterceptModel.Rank(DoublesInterceptModel.Classify(smashActual), Shot.Lift) == 0
            && DoublesInterceptModel.Rank(DoublesInterceptModel.Classify(smashActual), Shot.Drive) == 2, "Lift preferred over drive when low");
        Check(DoublesInterceptModel.Classify(atActive) == DoublesInterceptModel.ContactClass.OverheadActive
            && DoublesInterceptModel.Rank(DoublesInterceptModel.ContactClass.OverheadActive, Shot.Smash) == 0
            && DoublesInterceptModel.Rank(DoublesInterceptModel.ContactClass.OverheadActive, Shot.Clear) == 1, "High front contact favours attack");
        Check(DoublesInterceptModel.Rank(DoublesInterceptModel.ContactClass.OverheadPressed, Shot.Clear) == 0
            && DoublesInterceptModel.Rank(DoublesInterceptModel.ContactClass.OverheadPressed, Shot.Smash) == 2, "Behind contact favours clear");
        Check(!DoublesInterceptModel.PositionSummary(situation, deep).Contains("\n"), "Compact summary");
    }

    public static void Run(Action<bool, string> check, bool verbose = false)
    {
        checks = openings = branches = 0;
        externalCheck = check;
        foreach (var lesson in (Analysis.Lesson[])Enum.GetValues(typeof(Analysis.Lesson)))
            ValidateSituation(Analysis.GetOpening(lesson), verbose, lesson.ToString());
        Zones();
        TeachingExample();
        Console.WriteLine("INTERCEPT MODEL PASSED: " + checks + " checks; openings=" + openings + "; return branches=" + branches);
        externalCheck = null;
    }

    // "figures" prints the worked example of the plan document straight from the model.
    static void Figures()
    {
        var situation = Analysis.GetOpening(Analysis.Lesson.ChangeLine);
        Intercept reference = DoublesInterceptModel.Reference(situation);
        Vector3 landing = DoublesInterceptModel.Position(situation, DoublesInterceptModel.LandingT(situation));
        Console.WriteLine("flight " + situation.IncomingDuration.ToString("0.00") + " s; contact " + Point(situation.Contact)
            + "; lands " + Point(landing) + " (baseline distance " + (6.7f + landing.x).ToString("0.00") + " m)"
            + "; best zone " + DoublesInterceptModel.ZoneName(reference.Feet) + "; lands in " + DoublesInterceptModel.ZoneName(landing));
        var spots = new[] {
            ("start", situation.PlayerStart), ("reference", reference.Feet),
            ("deep", new Vector3(-5.9f, 0.13f, -1.5f)), ("net", new Vector3(-1f, 0.13f, -1.5f))
        };
        foreach (var (name, feet) in spots)
        {
            Intercept actual = DoublesInterceptModel.Resolve(situation, feet);
            string result = actual.Reachable
                ? "contact " + Point(actual.Contact) + " " + DoublesInterceptModel.PositionVerdictName(DoublesInterceptModel.JudgePosition(situation, actual))
                    + " class " + DoublesInterceptModel.Classify(actual)
                : "UNREACHABLE " + DoublesInterceptModel.MissReasonText(actual.Miss);
            Console.WriteLine(feet.x.ToString("0.00") + "/" + feet.z.ToString("0.00") + " " + name + ": " + result);
            Console.WriteLine("  " + DoublesInterceptModel.PositionSummary(situation, actual));
        }
    }

    // "geometry" runs the earlier analysis checks as a regression.
    public static void Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (args.Length > 0 && args[0] == "geometry") AnalysisGeometryChecks.Main();
        else if (args.Length > 0 && args[0] == "figures") Figures();
        else Run(null, true);
    }
}
