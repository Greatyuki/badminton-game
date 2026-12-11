// Copy to an isolated validation project's Assets/Editor with AnalysisGeometryChecks.cs.
// Camera captures deliberately do not claim to validate IMGUI layout.
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using Shot = DoublesSituationLesson.Shot;
using Stage = TacticalShotTrainer.Stage;
using Lesson = DoublesAnalysisLesson.Lesson;
using Opponent = DoublesAnalysisLesson.OpponentStyle;
using Direction = DoublesAnalysisLesson.Direction;
using Handling = DoublesAnalysisLesson.Handling;

[InitializeOnLoad]
public static class AnalyzerSmoke
{
    const string Active = "AnalyzerSmoke.Active";

    static AnalyzerSmoke()
    {
        EditorApplication.playModeStateChanged += state => {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Active, false))
                new GameObject("Analyzer validation").AddComponent<AnalyzerSmokeDriver>();
        };
    }

    public static void Run()
    {
        string project = Path.GetDirectoryName(Application.dataPath).Replace('\\', '/');
        if (!project.Contains("/Temp/") || !project.EndsWith("ValidationProject", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("AnalyzerSmoke may only run in an isolated Temp/*ValidationProject.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("Main Camera", typeof(Camera)).tag = "MainCamera";
        var light = new GameObject("Validation light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.2f;
        light.transform.rotation = Quaternion.Euler(45, -25, 0);
        RenderSettings.ambientLight = Color.gray;
        var court = new GameObject("TacticalCourt");
        var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Court/badminton_court.fbx");
        if (model == null) throw new InvalidOperationException("The real court FBX is required for visual checks.");
        UnityEngine.Object.Instantiate(model, court.transform);
        court.AddComponent<TacticalCourtSetup>();
        court.AddComponent<TacticalRallyPreview>();
        court.AddComponent<TacticalShotTrainer>();
        EditorSceneManager.SaveScene(court.scene, "Assets/AnalyzerSmoke.unity");
        SessionState.SetBool(Active, true);
        EditorApplication.EnterPlaymode();
    }

    public static void Finish(int code)
    {
        SessionState.SetBool(Active, false);
        EditorApplication.Exit(code);
    }
}

public sealed class AnalyzerSmokeDriver : MonoBehaviour
{
    const float Epsilon = .002f;
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    int checks, editorSearchErrors, analyzedBranches, difficultBranches, captures;
    bool failed;
    float deadline;
    TacticalShotTrainer trainer;
    Keyboard keyboard;
    Mouse mouse;

    void OnEnable()
    {
        Application.logMessageReceived += OnLog;
        deadline = Time.realtimeSinceStartup + 150f;
    }

    void OnDisable() => Application.logMessageReceived -= OnLog;

    void Update()
    {
        if (Time.realtimeSinceStartup > deadline)
        {
            Debug.LogError("ANALYZER VALIDATION TIMEOUT");
            AnalyzerSmoke.Finish(1);
        }
    }

    void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Exception && stack.Contains("UnityEditor.Search.SearchDatabase")
            && stack.Contains("UnityEditor.Search.SearchInit.IndexationOnStartup"))
        {
            editorSearchErrors++;
            return;
        }
        if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) failed = true;
    }

    void Check(bool valid, string message)
    {
        checks++;
        if (!valid) throw new Exception("ANALYZER CHECK FAILED: " + message);
    }

    static T Get<T>(object obj, string name) => (T)obj.GetType().GetField(name, Private).GetValue(obj);
    static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Private).SetValue(obj, value);
    static void Invoke(object obj, string name) => obj.GetType().GetMethod(name, Private).Invoke(obj, null);
    static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < Epsilon;
    static float Distance(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
    Transform Marker(string name) => trainer.transform.Find("Tactical Markers/" + name);
    Transform Shuttle => trainer.transform.Find("Recovery Training Visuals/Shuttle");
    LineRenderer Line(string name) => trainer.transform.Find("Recovery Training Visuals/" + name).GetComponent<LineRenderer>();

    void Keys(params Key[] keys)
    {
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
        InputSystem.Update();
        keyboard.MakeCurrent();
    }

    void Press(Key key)
    {
        Keys();
        Keys(key);
        Invoke(trainer, "Update");
        Keys();
        Invoke(trainer, "LateUpdate");
    }

    void Decision()
    {
        if (trainer.CurrentStage == Stage.Incoming)
        {
            Set(trainer, "elapsed", trainer.Situation.IncomingDuration);
            Invoke(trainer, "Update");
        }
        Invoke(trainer, "LateUpdate");
        Check(trainer.CurrentStage == Stage.ShotChoice, "incoming waits for a deliberate decision");
        Check(Near(Shuttle.localPosition, trainer.Situation.Contact), "incoming ends at authored contact");
    }

    void Eye(string context)
    {
        Vector3 expected = trainer.transform.TransformPoint(trainer.PlayerPosition + Vector3.up * DoublesSituationLesson.EyeHeight);
        Check(Near(Camera.main.transform.position, expected), context + " on-court first-person eye");
        Check(!Camera.main.orthographic && Camera.main.fieldOfView >= 78f, context + " perspective camera");
    }

    void FinishOutgoing()
    {
        Check(trainer.CurrentStage == Stage.Outgoing, "feasible shot launches outgoing flight");
        Set(trainer, "elapsed", trainer.Exchange.TimeToOpponent + .001f);
        Invoke(trainer, "Update");
        Invoke(trainer, "LateUpdate");
        Check(trainer.CurrentStage == Stage.RecoveryChoice, "outgoing flight waits for recovery choice");
        Check(Near(Shuttle.localPosition, trainer.Exchange.OpponentContact), "outgoing meets exact opponent contact");
    }

    void RecoverTo(Vector3 target)
    {
        target.x = Mathf.Clamp(target.x, -6.55f, -.35f);
        target.z = Mathf.Clamp(target.z, -2.9f, 2.9f);
        target.y = DoublesRecoveryLesson.Floor;
        int steps = 0;
        while (Distance(trainer.PlayerPosition, target) > Epsilon)
        {
            Vector3 before = trainer.PlayerPosition;
            Vector3 delta = target - before;
            Vector2 direction = new Vector2(-delta.z, delta.x);
            float seconds = Mathf.Min(.1f, direction.magnitude / DoublesRallyModel.MoveSpeed);
            trainer.MoveRecovery(direction.normalized, seconds);
            Check(Distance(before, trainer.PlayerPosition) <= DoublesRallyModel.MoveSpeed * seconds + Epsilon,
                "planning movement retains bounded steps");
            Check(++steps < 150, "recovery point reachable through planning controls");
        }
        Invoke(trainer, "LateUpdate");
    }

    void FinishReturn()
    {
        Check(trainer.CurrentStage == Stage.OpponentReturn && trainer.SelectedReturn != null, "confirmed return is available");
        Vector3 frozen = trainer.PlayerPosition;
        trainer.MoveRecovery(Vector2.up, .2f);
        Check(Near(frozen, trainer.PlayerPosition), "reply analysis is independent of keyboard reflexes");
        Set(trainer, "elapsed", trainer.SelectedReturn.Duration + .001f);
        Invoke(trainer, "Update");
        Invoke(trainer, "LateUpdate");
        Check(trainer.CurrentStage == Stage.Feedback, "every demonstrated reply ends with analysis, not a failed rally");
        Check(Near(Shuttle.localPosition, trainer.SelectedReturn.Contact), "reply ends at exact example contact");
        Check(Near(frozen, trainer.PlayerPosition), "reply does not silently teleport the observer");
    }

    Shot FeasibleShot()
    {
        foreach (Shot shot in trainer.Situation.Options)
            if (DoublesAnalysisLesson.Evaluate(trainer.Situation, shot, trainer.SelectedDirection,
                DoublesAnalysisLesson.IsServe(trainer.SelectedLesson, trainer.ShotNumber)).Feasible) return shot;
        throw new Exception("No feasible shot in the current example.");
    }

    void CheckReturnSame(DoublesRallyModel.ReturnRoute first, DoublesRallyModel.ReturnRoute second, string context)
    {
        Check(first != null && second != null && first.Name == second.Name && Near(first.Start, second.Start)
            && Near(first.Contact, second.Contact) && Mathf.Abs(first.Duration - second.Duration) < Epsilon,
            context + " same seeded opponent response");
    }

    IEnumerator Start()
    {
        IEnumerator tests = RunTests();
        while (true)
        {
            bool more = false;
            object next = null;
            try { more = tests.MoveNext(); if (more) next = tests.Current; }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                AnalyzerSmoke.Finish(1);
            }
            if (!more) yield break;
            yield return next;
        }
    }

    IEnumerator RunTests()
    {
        yield return null;
        trainer = UnityEngine.Object.FindFirstObjectByType<TacticalShotTrainer>();
        Check(trainer != null && trainer.enabled, "trainer starts");
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
        keyboard = InputSystem.AddDevice<Keyboard>("Analyzer validation keyboard");
        mouse = InputSystem.AddDevice<Mouse>("Analyzer validation mouse");
        Keys();
        AnalysisGeometryChecks.Run(Check);

        foreach (Lesson lesson in Enum.GetValues(typeof(Lesson)))
        foreach (Opponent opponent in Enum.GetValues(typeof(Opponent)))
        foreach (Direction direction in Enum.GetValues(typeof(Direction)))
        foreach (Shot shot in DoublesAnalysisLesson.GetOpening(lesson).Options)
        {
            string branch = lesson + "/" + opponent + "/" + direction + "/" + shot;
            trainer.ConfigureLesson(lesson, opponent);
            Check(trainer.SelectedLesson == lesson && trainer.SelectedOpponent == opponent, branch + " configuration retained");
            Decision();
            trainer.SetDirection(direction);
            Check(trainer.SelectedDirection == direction, branch + " route selection retained");
            Vector3 originalPlayer = trainer.PlayerPosition;
            Vector3 originalPartner = Marker("PARTNER").localPosition;
            Vector3 originalA = Marker("OPPONENT A").localPosition;
            Vector3 originalB = Marker("OPPONENT B").localPosition;
            Vector3 originalContact = trainer.Situation.Contact;
            var expected = DoublesAnalysisLesson.Evaluate(trainer.Situation, shot, direction, DoublesAnalysisLesson.IsServe(lesson, 1));
            trainer.ChooseShot(shot);
            if (!expected.Feasible)
            {
                Check(trainer.CurrentStage == Stage.ShotChoice && trainer.Response != null && !trainer.Response.Feasible,
                    branch + " unsuitable shot remains a decision");
                continue;
            }
            Check(trainer.Response.Feasible && Near(trainer.Response.Landing, expected.Landing), branch + " actual chosen direction used");
            Check(Near(Shuttle.localPosition, originalContact), branch + " shot begins at incoming contact");
            Check(!Line("Opponent return").enabled, branch + " example reply initially hidden");
            FinishOutgoing();
            Vector3 recovery = analyzedBranches % 4 == 0 ? new Vector3(-6.5f, DoublesRecoveryLesson.Floor, 2.8f)
                : analyzedBranches % 4 == 1 ? new Vector3(-.4f, DoublesRecoveryLesson.Floor, -2.8f)
                : analyzedBranches % 4 == 2 ? trainer.Exchange.PartnerPosition : trainer.Exchange.RecommendedPosition;
            RecoverTo(recovery);
            Check(trainer.ConfirmRecovery(), branch + " recovery confirmation succeeds");
            var route = trainer.SelectedReturn;
            var report = trainer.AnalysisReport;
            Check(report != null && Near(report.Contact, route.Contact), branch + " report matches the visible reply");
            Check(Near(route.Start, trainer.Exchange.OpponentContact) && Near(Shuttle.localPosition, route.Start),
                branch + " outgoing and reply are continuous");
            Check(Line("Opponent return").enabled && Near(Line("Opponent return").GetPosition(0), route.Start), branch + " full reply path displayed");
            Check(!string.IsNullOrWhiteSpace(trainer.Consequence) && !trainer.Consequence.Contains("\n")
                && !string.IsNullOrWhiteSpace(trainer.Instruction) && !trainer.Instruction.Contains("\n"), branch + " two compact feedback sentences");
            FinishReturn();
            analyzedBranches++;
            if (report.Level == Handling.Difficult) difficultBranches++;

            var exchange = trainer.Exchange;
            var response = trainer.Response;
            trainer.RetryRecovery();
            Check(trainer.CurrentStage == Stage.RecoveryChoice && trainer.Exchange == exchange && trainer.Response == response,
                branch + " recovery retry preserves shot context");
            RecoverTo(exchange.RecommendedPosition);
            Check(trainer.ConfirmRecovery(), branch + " alternative recovery is accepted");
            CheckReturnSame(route, trainer.SelectedReturn, branch + " recovery change cannot retarget opponent");
            FinishReturn();
            trainer.CompareChoice();
            Check(trainer.CurrentStage == Stage.ShotChoice && trainer.ShotNumber == 1 && Near(trainer.Situation.Contact, originalContact),
                branch + " comparison returns to same decision");
            Check(Near(trainer.PlayerPosition, originalPlayer) && Near(Marker("PARTNER").localPosition, originalPartner)
                && Near(Marker("OPPONENT A").localPosition, originalA) && Near(Marker("OPPONENT B").localPosition, originalB),
                branch + " comparison restores all four positions");
            Check(!string.IsNullOrWhiteSpace(trainer.CompareSummary), branch + " comparison retains prior result");
            trainer.SetDirection(direction);
            trainer.ChooseShot(shot);
            FinishOutgoing();
            RecoverTo(recovery);
            Check(trainer.ConfirmRecovery(), branch + " repeated comparison confirms");
            CheckReturnSame(route, trainer.SelectedReturn, branch + " repeated same choice");
            FinishReturn();
        }
        Check(analyzedBranches > 45, "all lesson/style/direction combinations include feasible analyses");
        Check(difficultBranches > 0, "difficult positions are actually exercised without a fatal result");

        TestContinuation();
        TestControls();
        TestMotion();
        TestCameraLifecycle();
        InputSystem.RemoveDevice(keyboard);
        InputSystem.RemoveDevice(mouse);
        yield return null;
        Debug.Log("ANALYZER VALIDATION: checks=" + checks + "; analyzed opening branches=" + analyzedBranches
            + "; difficult but nonfatal=" + difficultBranches + "; camera-only captures=" + captures
            + "; runtime errors=" + failed + "; separate editor search errors=" + editorSearchErrors);
        AnalyzerSmoke.Finish(failed ? 1 : 0);
    }

    void TestContinuation()
    {
        trainer.ConfigureLesson(Lesson.ServeNet, Opponent.Net);
        Decision();
        trainer.ChooseShot(Shot.ShortServe);
        FinishOutgoing();
        RecoverTo(trainer.Exchange.RecommendedPosition);
        Check(trainer.ConfirmRecovery(), "serve reply confirmed");
        FinishReturn();
        var route = trainer.SelectedReturn;
        var report = trainer.AnalysisReport;
        Vector3 partner = Marker("PARTNER").localPosition;
        Vector3 opponentA = Marker("OPPONENT A").localPosition;
        Vector3 opponentB = Marker("OPPONENT B").localPosition;
        trainer.ContinueExample();
        Check(trainer.CurrentStage == Stage.ShotChoice && trainer.ShotNumber == 2, "explicit hypothetical continuation advances once");
        Check(Near(trainer.Situation.Contact, route.Contact) && Near(Shuttle.localPosition, route.Contact)
            && Near(trainer.PlayerPosition, report.SuggestedFeet), "next decision uses exact demonstrated contact and declared example feet");
        Check(Near(trainer.Situation.PartnerStart, partner) && Near(trainer.Situation.OpponentAStart, opponentA)
            && Near(trainer.Situation.OpponentBStart, opponentB), "continuation retains other three players");
        Check(Array.IndexOf(trainer.Situation.Options, Shot.ShortServe) < 0, "rally following a serve cannot serve again");
        Check(trainer.AnalysisReport == null && trainer.Exchange == null && !Line("Opponent return").enabled,
            "prior analysis cleared for new decision");
        Eye("hypothetical continuation");
        Vector3 secondPlayer = trainer.PlayerPosition;
        Vector3 secondContact = trainer.Situation.Contact;
        trainer.SetDirection(Direction.Cross);
        Shot shot = FeasibleShot();
        trainer.ChooseShot(shot);
        FinishOutgoing();
        RecoverTo(trainer.Exchange.RecommendedPosition);
        Check(trainer.ConfirmRecovery(), "second exchange confirmed");
        FinishReturn();
        var secondRoute = trainer.SelectedReturn;
        trainer.CompareChoice();
        Check(trainer.CurrentStage == Stage.ShotChoice && trainer.ShotNumber == 2 && Near(trainer.PlayerPosition, secondPlayer)
            && Near(trainer.Situation.Contact, secondContact), "mid-rally comparison restores current checkpoint, not lesson opening");
        Check(Near(Marker("PARTNER").localPosition, partner) && Near(Marker("OPPONENT A").localPosition, opponentA)
            && Near(Marker("OPPONENT B").localPosition, opponentB), "mid-rally comparison restores all checkpoint markers");
        trainer.SetDirection(Direction.Cross);
        trainer.ChooseShot(shot);
        FinishOutgoing();
        RecoverTo(trainer.Exchange.RecommendedPosition);
        Check(trainer.ConfirmRecovery(), "second exchange repeat confirmed");
        CheckReturnSame(secondRoute, trainer.SelectedReturn, "mid-rally comparison");
        FinishReturn();
    }

    void TestControls()
    {
        trainer.ConfigureLesson(Lesson.ServeNet, Opponent.Drop);
        Check(trainer.CurrentStage == Stage.ShotChoice && trainer.Situation.Options.Length == 1,
            "zero-duration serve opens directly at decision with one option");
        Press(Key.Digit2);
        Press(Key.Digit3);
        Press(Key.Numpad2);
        Press(Key.Numpad3);
        Check(trainer.CurrentStage == Stage.ShotChoice, "unavailable number keys neither throw nor select an unrelated shot");
        Press(Key.Digit1);
        Check(trainer.CurrentStage == Stage.Outgoing && trainer.Response.Shot == Shot.ShortServe, "serve key chooses contextual option");
        float elapsed = Get<float>(trainer, "elapsed");
        Vector3 player = trainer.PlayerPosition;
        trainer.TogglePause();
        Invoke(trainer, "Update");
        trainer.MoveRecovery(Vector2.up, .2f);
        Check(Get<float>(trainer, "elapsed") == elapsed && Near(player, trainer.PlayerPosition)
            && !trainer.ConfirmRecovery(), "pause freezes flight and recovery commands");
        Press(Key.Tab);
        Check(Get<float>(trainer, "elapsed") == elapsed && !Get<bool>(trainer, "lookAtBall"), "paused court observation remains available");
        Press(Key.F);
        Check(Get<float>(trainer, "elapsed") == elapsed && Get<bool>(trainer, "lookAtBall"), "paused tracking remains available");
        Press(Key.R);
        Check(!trainer.IsPaused && trainer.CurrentStage == Stage.ShotChoice && trainer.ShotNumber == 1
            && trainer.SelectedLesson == Lesson.ServeNet && trainer.SelectedOpponent == Opponent.Drop, "reset retains selected lesson and opponent");
        trainer.ConfigureLesson(Lesson.CoverPartner, Opponent.Smash);
        Decision();
        Eye("decision");
        Check(Camera.main.fieldOfView >= 90f, "deliberate decisions offer expanded field of view");
        Set(trainer, "elapsed", 1000f);
        Invoke(trainer, "Update");
        Check(trainer.CurrentStage == Stage.ShotChoice && trainer.Response == null, "decision has no reaction timeout");
    }

    void TestMotion()
    {
        trainer.ConfigureLesson(Lesson.ChangeLine, Opponent.Smash);
        Decision();
        Capture("analysis-first-person-1280.png", 1280, 720);
        Capture("analysis-first-person-800.png", 800, 600);
        Stage stage = trainer.CurrentStage;
        float elapsed = Get<float>(trainer, "elapsed");
        Vector3 player = trainer.PlayerPosition;
        Vector3 cameraPosition = Camera.main.transform.position;
        Quaternion cameraRotation = Camera.main.transform.rotation;
        bool lookAtBall = Get<bool>(trainer, "lookAtBall");
        Vector2 lookOffset = Get<Vector2>(trainer, "lookOffset");
        trainer.ShowShotMotion(FeasibleShot());
        Invoke(trainer, "LateUpdate");
        Check(trainer.IsMotionDemo && trainer.DemoInfo != null && !string.IsNullOrWhiteSpace(trainer.DemoInfo.SourceId),
            "shot action demo is visible and traceable");
        Check(Vector3.Distance(Camera.main.transform.position, cameraPosition) > 1f, "demo uses inspectable external view");
        var demo = UnityEngine.Object.FindFirstObjectByType<BadmintonMotionDemo>();
        Check(demo != null, "schematic body and racket component exists");
        if (trainer.DemoPlaying) trainer.ToggleMotionDemo();
        Check(!trainer.DemoPlaying, "demo playback pauses");
        trainer.SeekMotionDemo(.3f);
        float frozenDemo = trainer.DemoProgress;
        Invoke(demo, "Update");
        Check(Mathf.Abs(frozenDemo - trainer.DemoProgress) < Epsilon, "paused demonstration progress stays fixed");
        foreach (float progress in new[] { 0f, .3f, BadmintonMotionDemo.ContactProgress, .9f, 1f })
        {
            trainer.SeekMotionDemo(progress);
            Invoke(trainer, "Update");
            Invoke(trainer, "LateUpdate");
            Check(Mathf.Abs(trainer.DemoProgress - progress) < Epsilon && !string.IsNullOrWhiteSpace(trainer.DemoPhase),
                "motion scrub exposes phase " + progress);
            Check(Get<float>(trainer, "elapsed") == elapsed && trainer.CurrentStage == stage && Near(trainer.PlayerPosition, player),
                "motion scrub does not advance rally or teleport observer");
            if (Mathf.Abs(progress - BadmintonMotionDemo.ContactProgress) < Epsilon)
                Check(Near(demo.RacketPosition, trainer.Situation.Contact), "racket face meets actual shot contact");
        }
        trainer.SeekMotionDemo(BadmintonMotionDemo.ContactProgress);
        Capture("analysis-action-1280.png", 1280, 720);
        Capture("analysis-action-800.png", 800, 600);
        trainer.ToggleMotionDemo();
        Check(trainer.DemoPlaying, "demonstration can resume after scrubbing");
        trainer.CloseMotionDemo();
        Invoke(trainer, "LateUpdate");
        Check(!trainer.IsMotionDemo && Get<float>(trainer, "elapsed") == elapsed && trainer.CurrentStage == stage,
            "closing demo preserves decision and elapsed time");
        Check(Near(Camera.main.transform.position, cameraPosition) && Quaternion.Angle(Camera.main.transform.rotation, cameraRotation) < .01f
            && Get<bool>(trainer, "lookAtBall") == lookAtBall && Get<Vector2>(trainer, "lookOffset") == lookOffset,
            "closing demo restores first-person viewpoint and look controls");
        Check(!trainer.transform.Find("Motion demonstration - schematic").gameObject.activeSelf,
            "closing demo hides its schematic body and racket");
        trainer.ChooseShot(FeasibleShot());
        FinishOutgoing();
        RecoverTo(trainer.Exchange.RecommendedPosition);
        Check(trainer.ConfirmRecovery(), "motion receiving example confirmed");
        FinishReturn();
        Vector3 receivingContact = trainer.SelectedReturn.Contact;
        trainer.ShowMotionDemo();
        trainer.SeekMotionDemo(BadmintonMotionDemo.ContactProgress);
        Check(trainer.IsMotionDemo && Near(demo.RacketPosition, receivingContact), "receiving demo uses selected return contact");
        trainer.CloseMotionDemo();
        Check(trainer.CurrentStage == Stage.Feedback, "receiving demo returns to analysis");
        trainer.ShowMotionDemo();
        trainer.ResetRally();
        Check(!trainer.IsMotionDemo && trainer.ShotNumber == 1, "reset closes active demonstration");

        trainer.ConfigureLesson(Lesson.ServeNet, Opponent.Net);
        Decision();
        trainer.ShowShotMotion(Shot.ShortServe);
        trainer.SeekMotionDemo(BadmintonMotionDemo.ContactProgress);
        Check(trainer.IsMotionDemo && Near(demo.RacketPosition, trainer.Situation.Contact),
            "short serve racket meets the actual low contact point");
        Transform demoRoot = trainer.transform.Find("Motion demonstration - schematic");
        foreach (string legName in new[] { "Left leg", "Right leg" })
        {
            var leg = demoRoot.Find(legName).GetComponent<LineRenderer>();
            Vector3 foot = leg.GetPosition(leg.positionCount - 1);
            Check(foot.x <= -1.98f, "short serve " + legName + " foot stays behind the short service line at contact");
        }
        trainer.CloseMotionDemo();
        Check(!demoRoot.gameObject.activeSelf && trainer.CurrentStage == Stage.ShotChoice,
            "closing short serve demo hides the body and restores the decision");
        trainer.ResetRally();
        Check(!trainer.IsMotionDemo && trainer.ShotNumber == 1 && trainer.CurrentStage == Stage.ShotChoice,
            "short serve demo reset retains a fresh serve decision");
    }

    void TestCameraLifecycle()
    {
        trainer.ConfigureLesson(Lesson.ChangeLine, Opponent.Net);
        Decision();
        Transform host = trainer.transform;
        host.SetPositionAndRotation(new Vector3(3, 2, -4), Quaternion.Euler(5, 42, 3));
        host.localScale = new Vector3(1.2f, .8f, 1.5f);
        Invoke(trainer, "LateUpdate");
        Eye("transformed court");
        host.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        host.localScale = Vector3.one;
        Vector3 originalPosition = Get<Vector3>(trainer, "originalCameraPosition");
        Quaternion originalRotation = Get<Quaternion>(trainer, "originalCameraRotation");
        float originalFov = Get<float>(trainer, "originalFieldOfView");
        trainer.enabled = false;
        Check(Near(Camera.main.transform.position, originalPosition) && Quaternion.Angle(Camera.main.transform.rotation, originalRotation) < .01f
            && Mathf.Abs(Camera.main.fieldOfView - originalFov) < Epsilon, "component disable restores editor camera");
        Check(!host.Find("Recovery Training Visuals").gameObject.activeSelf, "component disable hides owned visuals");
        trainer.enabled = true;
        Invoke(trainer, "LateUpdate");
        Eye("reenabled analyzer");
    }

    void Capture(string filename, int width, int height)
    {
        Check(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null, "graphics device required for camera validation");
        Camera camera = Camera.main;
        RenderTexture oldTarget = camera.targetTexture;
        RenderTexture oldActive = RenderTexture.active;
        Rect oldRect = camera.rect;
        var texture = new RenderTexture(width, height, 24);
        var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = texture;
            camera.rect = new Rect(0, 0, 1, 1);
            camera.Render();
            RenderTexture.active = texture;
            pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            pixels.Apply();
            Color32[] data = pixels.GetPixels32();
            Color32 reference = data[0];
            int varied = 0, minimum = 255, maximum = 0;
            foreach (Color32 pixel in data)
            {
                int difference = Math.Abs(pixel.r - reference.r) + Math.Abs(pixel.g - reference.g) + Math.Abs(pixel.b - reference.b);
                if (difference > 25) varied++;
                minimum = Math.Min(minimum, Math.Min(pixel.r, Math.Min(pixel.g, pixel.b)));
                maximum = Math.Max(maximum, Math.Max(pixel.r, Math.Max(pixel.g, pixel.b)));
            }
            Check(maximum - minimum > 35 && varied > data.Length / 50, filename + " contains nonblank scene pixels");
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../Logs/AnalysisValidation"));
            Directory.CreateDirectory(folder);
            string output = Path.Combine(folder, filename);
            File.WriteAllBytes(output, pixels.EncodeToPNG());
            captures++;
            Debug.Log("ANALYZER SNAPSHOT: " + output + " (camera only; excludes IMGUI)");
        }
        finally
        {
            camera.targetTexture = oldTarget;
            camera.rect = oldRect;
            RenderTexture.active = oldActive;
            Destroy(texture);
            Destroy(pixels);
        }
    }
}
