using UnityEngine;
using Shot = DoublesSituationLesson.Shot;
using Analysis = DoublesAnalysisLesson;

public sealed partial class TacticalShotTrainer
{
    public Analysis.Lesson SelectedLesson { get; private set; }
    public Analysis.OpponentStyle SelectedOpponent { get; private set; }
    public Analysis.Direction SelectedDirection { get; private set; }
    public Analysis.HandlingReport AnalysisReport { get; private set; }
    public DoublesRallyModel.ReturnRoute SelectedReturn => returnRoute;
    public string CompareSummary { get; private set; } = "";
    public bool IsMotionDemo { get; private set; }
    public float DemoProgress => motionDemo != null ? motionDemo.Progress : 0f;
    public bool DemoPlaying => IsMotionDemo && !demoPaused && motionDemo.IsPlaying;
    public string DemoPhase => motionDemo != null ? motionDemo.PhaseLabel : "";
    public Analysis.MotionInfo DemoInfo { get; private set; }

    private DoublesSituationLesson.Situation checkpoint;
    private int checkpointShotNumber, checkpointSeed, branchSeed;
    private BadmintonMotionDemo motionDemo;
    private bool demoPaused, demoOverhead, demoServe, savedLookAtBall;
    private Vector2 savedLookOffset;
    private Vector3 demoFeet, demoContact, savedShuttle;
    private bool[] savedLineVisibility;

    public void ConfigureLesson(Analysis.Lesson lesson, Analysis.OpponentStyle opponent)
    {
        if (!initialized) return;
        SelectedOpponent = opponent;
        LoadSituation((int)lesson);
    }

    public void SetDirection(Analysis.Direction direction)
    {
        if (CurrentStage == Stage.ShotChoice && !paused && !IsMotionDemo)
            SelectedDirection = direction;
    }

    private void CaptureCheckpoint()
    {
        // Situations are immutable during a branch; a continuation creates a new instance.
        checkpoint = Situation;
        checkpointShotNumber = ShotNumber;
        checkpointSeed = branchSeed;
    }

    private void SaveComparison()
    {
        if (Response == null || AnalysisReport == null) return;
        CompareSummary = Response.Name + " / 距网 " + (-ChosenPosition.x).ToString("0.0")
            + "m，" + (ChosenPosition.z >= 0f ? "左 " : "右 ") + Mathf.Abs(ChosenPosition.z).ToString("0.0")
            + "m / " + AnalysisReport.Label + " / " + returnRoute.Name;
    }

    public void CompareChoice()
    {
        if (!initialized || IsMotionDemo || paused || CurrentStage != Stage.Feedback || checkpoint == null) return;
        SaveComparison();
        Situation = checkpoint;
        ShotNumber = checkpointShotNumber;
        branchSeed = checkpointSeed;
        ClearBranch();
        SetPlayerStart();
        MoveMarker("PARTNER", Situation.PartnerStart);
        MoveMarker("OPPONENT A", Situation.OpponentAStart);
        MoveMarker("OPPONENT B", Situation.OpponentBStart);
        shuttle.localPosition = Situation.Contact;
        EnterShotChoice();
    }

    public void ContinueExample()
    {
        if (!initialized || paused || IsMotionDemo || CurrentStage != Stage.Feedback || AnalysisReport == null) return;
        // The next intercept starts from where the player actually recovered, not the suggested feet.
        Situation = DoublesRallyModel.NextSituation(returnRoute, PlayerPosition,
            markers.Find("PARTNER").localPosition, markers.Find("OPPONENT A").localPosition,
            markers.Find("OPPONENT B").localPosition);
        Situation.Context = "从你的回位位置出发，先为这拍来球取位。";
        ShotNumber++;
        branchSeed = unchecked(branchSeed * 31 + 17);
        CompareSummary = "";
        ClearBranch();
        SetPlayerStart();
        Consequence = "下一拍先取位，再决定回球。";
        Instruction = "站位越理想，击球点越高、越靠身前。";
        if (Situation.IncomingDuration <= 0f) { EnterShotChoice(); return; }
        // Show the incoming ball before the paused intercept question.
        flightMode = FlightMode.Preview;
        flightLimit = DoublesInterceptModel.LandingT(Situation);
        elapsed = 0f;
        CurrentStage = Stage.Incoming;
        shuttle.localPosition = Situation.IncomingStart;
        Flash(Situation.IncomingStart);
        lookAtBall = true;
        lookOffset = Vector2.zero;
        scroll = Vector2.zero;
        UpdateView();
    }

    private void ClearBranch()
    {
        Response = null;
        Exchange = null;
        PositionReport = null;
        AnalysisReport = null;
        returnRoute = null;
        ChosenPosition = Vector3.zero;
        HintUsed = false;
        EditingPartnerPosition = false;
        elapsed = recoveryTime = 0f;
        Feedback = ShotFeedback = notice = Consequence = Instruction = "";
        foreach (var line in BranchLines()) line.enabled = false;
    }

    private LineRenderer[] BranchLines() => new[] {
        recoveryLine, partnerLine, areaLine, dangerLine, returnLine, receiveLine, zoneLine
    };

    public void ShowMotionDemo()
    {
        if (Situation == null) return;
        ShowShotMotion(Response != null ? Response.Shot : Situation.Options[0]);
    }

    public void ShowShotMotion(Shot shot)
    {
        if (!initialized || IsMotionDemo || (CurrentStage != Stage.ShotChoice && CurrentStage != Stage.Feedback)) return;
        if (CurrentStage == Stage.ShotChoice && System.Array.IndexOf(Situation.Options, shot) < 0) return;
        bool receiving = CurrentStage == Stage.Feedback && AnalysisReport != null;
        demoServe = !receiving && Analysis.IsServe(SelectedLesson, ShotNumber);
        demoFeet = receiving ? AnalysisReport.SuggestedFeet : Situation.PlayerStart;
        demoContact = receiving ? AnalysisReport.Contact : Situation.Contact;
        demoOverhead = demoContact.y >= 1.65f;
        DemoInfo = receiving ? AnalysisReport.Motion : Analysis.GetMotion(Situation, shot, demoServe);
        savedLookAtBall = lookAtBall;
        savedLookOffset = lookOffset;
        savedShuttle = shuttle.localPosition;
        var lines = BranchLines();
        savedLineVisibility = new bool[lines.Length];
        for (int i = 0; i < lines.Length; i++) { savedLineVisibility[i] = lines[i].enabled; lines[i].enabled = false; }
        if (motionDemo == null) motionDemo = gameObject.AddComponent<BadmintonMotionDemo>();
        motionDemo.Play(demoFeet, demoContact, demoOverhead, demoServe, transform);
        demoPaused = false;
        IsMotionDemo = true;
        shuttle.localPosition = demoContact;
        UpdateView();
    }

    public void ToggleMotionDemo()
    {
        if (!IsMotionDemo) return;
        if (!motionDemo.IsPlaying)
        {
            motionDemo.Play(demoFeet, demoContact, demoOverhead, demoServe, transform);
            demoPaused = false;
        }
        else demoPaused = !demoPaused;
        motionDemo.SetPaused(demoPaused);
    }

    public void SeekMotionDemo(float progress)
    {
        if (!IsMotionDemo) return;
        if (!motionDemo.IsPlaying) motionDemo.Play(demoFeet, demoContact, demoOverhead, demoServe, transform);
        demoPaused = true;
        motionDemo.SetPaused(true);
        motionDemo.SetProgress(progress);
    }

    public void CloseMotionDemo()
    {
        if (!IsMotionDemo) return;
        motionDemo.Stop();
        IsMotionDemo = false;
        lookAtBall = savedLookAtBall;
        lookOffset = savedLookOffset;
        shuttle.localPosition = savedShuttle;
        var lines = BranchLines();
        for (int i = 0; i < lines.Length; i++) lines[i].enabled = savedLineVisibility[i];
        UpdateView();
    }

    private void UpdateDemoView()
    {
        Vector3 center = Vector3.Lerp(demoFeet, demoContact, 0.5f);
        center.y = Mathf.Max(1.3f, demoContact.y * 0.55f);
        Vector3 target = transform.TransformPoint(center);
        Vector3 eye = transform.TransformPoint(center + new Vector3(-3.7f, 1.9f, -4.2f));
        view.fieldOfView = 52f;
        view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye, transform.up));
    }
}
