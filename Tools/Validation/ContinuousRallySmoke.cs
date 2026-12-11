// Copy to an isolated project's Assets/Editor. Never run in the user's active project.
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

[InitializeOnLoad]
public static class ContinuousRallySmoke
{
    const string Active = "ContinuousRallySmoke.Active";
    static ContinuousRallySmoke()
    {
        EditorApplication.playModeStateChanged += state => {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Active, false))
                new GameObject("Continuous rally validation").AddComponent<ContinuousRallySmokeDriver>();
        };
    }
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("Main Camera", typeof(Camera)).tag = "MainCamera";
        var light = new GameObject("Validation light").AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.2f;
        light.transform.rotation = Quaternion.Euler(45, -25, 0);
        RenderSettings.ambientLight = Color.gray;
        var court = new GameObject("TacticalCourt");
        var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Court/badminton_court.fbx");
        if (model != null) UnityEngine.Object.Instantiate(model, court.transform);
        court.AddComponent<TacticalCourtSetup>(); court.AddComponent<TacticalRallyPreview>(); court.AddComponent<TacticalShotTrainer>();
        EditorSceneManager.SaveScene(court.scene, "Assets/ContinuousRallySmoke.unity");
        SessionState.SetBool(Active, true); EditorApplication.EnterPlaymode();
    }
    public static void Finish(int code) { SessionState.SetBool(Active, false); EditorApplication.Exit(code); }
}

public sealed class ContinuousRallySmokeDriver : MonoBehaviour
{
    const float StepSeconds = .02f, Epsilon = .001f;
    const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    int checks, editorSearchErrors, completedReturns;
    bool failed;
    float deadline;
    TacticalShotTrainer trainer;
    Keyboard keyboard;
    Mouse mouse;
    void OnEnable() { Application.logMessageReceived += OnLog; deadline = Time.realtimeSinceStartup + 85f; }
    void OnDisable() => Application.logMessageReceived -= OnLog;
    void Update()
    {
        if (Time.realtimeSinceStartup > deadline) { Debug.LogError("CONTINUOUS RALLY VALIDATION TIMEOUT"); ContinuousRallySmoke.Finish(1); }
    }
    void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Exception && stack.Contains("UnityEditor.Search.SearchDatabase") && stack.Contains("UnityEditor.Search.SearchInit.IndexationOnStartup"))
        { editorSearchErrors++; return; }
        if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) failed = true;
    }
    void Check(bool valid, string message)
    {
        checks++;
        if (!valid) throw new Exception("CONTINUOUS RALLY CHECK FAILED: " + message);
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
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); InputSystem.Update(); keyboard.MakeCurrent();
    }
    void Press(Key key) { Keys(); Keys(key); Invoke(trainer, "Update"); Keys(); Invoke(trainer, "LateUpdate"); }
    void Decision()
    {
        Set(trainer, "elapsed", trainer.Situation.IncomingDuration);
        Invoke(trainer, "Update"); Invoke(trainer, "LateUpdate");
        Check(trainer.CurrentStage == Stage.ShotChoice, "incoming stops for deliberate decision");
    }
    void Eye(string context)
    {
        Vector3 expected = trainer.transform.TransformPoint(trainer.PlayerPosition + Vector3.up * DoublesSituationLesson.EyeHeight);
        Check(Near(Camera.main.transform.position, expected), context + " moving player eye");
        float fov = trainer.IsPaused || trainer.CurrentStage == Stage.ShotChoice || trainer.CurrentStage == Stage.RecoveryChoice ? 96f : 78f;
        Check(!Camera.main.orthographic && Mathf.Abs(Camera.main.fieldOfView - fov) < Epsilon, context + " context-sensitive FOV");
    }
    void Steer(Vector3 target, float seconds)
    {
        Vector3 delta = target - trainer.PlayerPosition, before = trainer.PlayerPosition;
        Vector2 direction = new Vector2(-delta.z, delta.x);
        trainer.MoveRecovery(direction.normalized, Mathf.Min(seconds, direction.magnitude / DoublesRallyModel.MoveSpeed));
        Check(Distance(before, trainer.PlayerPosition) <= DoublesRallyModel.MoveSpeed * seconds + Epsilon, "no movement teleport");
        Check(Mathf.Abs(trainer.PlayerPosition.y - DoublesRecoveryLesson.Floor) < Epsilon, "movement on court floor");
    }
    void Tick(float seconds)
    {
        // Exact simulated interval; Update supplies Unity's frame delta. Never write player position or phase.
        Set(trainer, "elapsed", Get<float>(trainer, "elapsed") + seconds - Time.deltaTime);
        Invoke(trainer, "Update"); Invoke(trainer, "LateUpdate");
    }
    void RecoverTo(Vector3 target)
    {
        int steps = 0;
        while (trainer.CurrentStage == Stage.Outgoing)
        {
            Steer(target, StepSeconds); Tick(StepSeconds);
            Check(++steps < 250, "bounded outgoing flight");
        }
        Check(trainer.CurrentStage == Stage.RecoveryChoice, "opponent contact waits for confirmation");
        // Planning pause allows repositioning; the model independently reports late recovery.
        while (Distance(trainer.PlayerPosition, target) > Epsilon)
        { Steer(target, StepSeconds); Check(++steps < 500, "planning movement reaches point without teleport"); }
        Invoke(trainer, "LateUpdate");
    }
    bool Receive(bool steer)
    {
        var route = trainer.PositionReport.Route;
        int steps = 0;
        while (trainer.CurrentStage == Stage.OpponentReturn)
        {
            float elapsed = Get<float>(trainer, "elapsed");
            float step = Mathf.Min(StepSeconds, Mathf.Max(.0001f, route.Duration - elapsed));
            Vector3 before = trainer.PlayerPosition;
            if (steer) Steer(route.ReceivePosition, step);
            if (elapsed < DoublesRallyModel.ReactionDelay) Check(Near(before, trainer.PlayerPosition), "actual reaction delay respected");
            Tick(step); Check(++steps < 250, "bounded return flight");
        }
        Check(Near(Shuttle.localPosition, route.Contact), "exact returning contact");
        return trainer.CurrentStage == Stage.ShotChoice;
    }
    void Circle(string name, Vector3 center, float radius)
    {
        var line = Line(name);
        Check(line.enabled && line.positionCount > 16, name + " precise circle");
        for (int i = 0; i < line.positionCount; i++) Check(Mathf.Abs(Distance(line.GetPosition(i), center) - radius) < Epsilon, name + " exact radius");
    }
    IEnumerator Start()
    {
        IEnumerator tests = RunTests();
        while (true)
        {
            bool more = false; object next = null;
            try { more = tests.MoveNext(); if (more) next = tests.Current; }
            catch (Exception exception) { Debug.LogException(exception); ContinuousRallySmoke.Finish(1); }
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
        keyboard = InputSystem.AddDevice<Keyboard>("Continuous rally validation keyboard");
        mouse = InputSystem.AddDevice<Mouse>("Continuous rally validation mouse"); Keys();
        for (int scenario = 0; scenario < DoublesSituationLesson.Count; scenario++)
        {
            trainer.LoadSituation(scenario); Decision();
            Vector3 forward = trainer.transform.InverseTransformDirection(Camera.main.transform.forward);
            Check(forward.x > .97f && forward.y < 0f && forward.y > -.2f, "decision faces net and floor, not ceiling");
            Eye("decision " + scenario);
            Set(trainer, "elapsed", 1000f); Invoke(trainer, "Update");
            Check(trainer.CurrentStage == Stage.ShotChoice && trainer.Response == null, "no timeout auto-choice");
            trainer.TogglePause(); float frozen = Get<float>(trainer, "elapsed");
            Quaternion before = Camera.main.transform.rotation;
            Vector2 screen = Camera.main.pixelRect.center;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = screen, delta = new Vector2(60, -30) }.WithButton(MouseButton.Right));
            InputSystem.Update(); mouse.MakeCurrent(); Invoke(trainer, "Update"); Invoke(trainer, "LateUpdate");
            Check(Get<float>(trainer, "elapsed") == frozen && Quaternion.Angle(before, Camera.main.transform.rotation) > 1f, "paused free look does not advance time");
            InputSystem.QueueStateEvent(mouse, new MouseState { position = screen }); InputSystem.Update();
            Press(Key.F); Check(Get<bool>(trainer, "lookAtBall") && Get<float>(trainer, "elapsed") == frozen, "F tracks ball while paused");
            Press(Key.Tab); Check(!Get<bool>(trainer, "lookAtBall") && Get<float>(trainer, "elapsed") == frozen, "Tab observes court while paused");
            Eye("paused court"); trainer.TogglePause();
        }
        Capture("continuous-decision.png");
        int openings = 0;
        for (int scenario = 0; scenario < DoublesSituationLesson.Count; scenario++)
        foreach (Shot opening in DoublesSituationLesson.GetSituation(scenario).Options)
        {
            openings++; trainer.LoadSituation(scenario); Decision();
            for (int turn = 0; turn < 3; turn++)
            {
                string branch = scenario + "/" + opening + "/turn " + (turn + 1);
                Shot shot = turn == 0 ? opening : trainer.Situation.Options[turn % trainer.Situation.Options.Length];
                Vector3 contact = trainer.Situation.Contact, priorPlayer = trainer.PlayerPosition;
                int shotNumber = trainer.ShotNumber;
                trainer.ChooseShot(shot);
                Check(trainer.CurrentStage == Stage.Outgoing && trainer.Response.Feasible, branch + " legal shot begins");
                var exchange = trainer.Exchange;
                Check(!string.IsNullOrEmpty(exchange.SourceId), branch + " traceable formation");
                Check(Near(Shuttle.localPosition, contact) && Near(priorPlayer, trainer.PlayerPosition), branch + " transition continuity");
                Check(!Line("Suggested area").enabled && !Line("Opponent return").enabled, branch + " answers initially hidden");
                trainer.ShowHint(); Check(trainer.HintUsed, branch + " requested hint recorded");
                Circle("Suggested area", exchange.RecommendedPosition, .15f);
                RecoverTo(exchange.RecommendedPosition);
                Check(Near(Shuttle.localPosition, exchange.OpponentContact), branch + " true outgoing intercept");
                Eye(branch + " recovery");
                Check(trainer.ConfirmRecovery() && trainer.CurrentStage == Stage.OpponentReturn, branch + " confirmation launches reply");
                var report = trainer.PositionReport; var route = report.Route;
                Check(Near(Shuttle.localPosition, exchange.OpponentContact) && Near(route.Start, exchange.OpponentContact), branch + " continuous return origin");
                Check(Line("Opponent return").enabled && Near(Line("Opponent return").GetPosition(0), route.Start), branch + " visible full return route");
                Check(!string.IsNullOrEmpty(route.SourceId), branch + " traceable reply");
                Check(!string.IsNullOrEmpty(trainer.Consequence) && !trainer.Consequence.Contains("\n") && !string.IsNullOrEmpty(trainer.Instruction) && !trainer.Instruction.Contains("\n"), branch + " two short teaching sentences");
                Vector3 partner = Marker("PARTNER").localPosition, opponentA = Marker("OPPONENT A").localPosition, opponentB = Marker("OPPONENT B").localPosition;
                Invoke(trainer, "LateUpdate"); Eye(branch + " return flight");
                if (openings == 1 && turn == 0) Capture("continuous-opponent-return.png");
                bool received = Receive(true);
                Check(received == report.Reachable, branch + " timing prediction matches movement; margin=" + report.TimeMargin);
                Check(received, branch + " recommended point continues rally; margin=" + report.TimeMargin);
                completedReturns++;
                Check(trainer.ShotNumber == shotNumber + 1 && Near(trainer.Situation.Contact, route.Contact), branch + " next actual contact");
                Check(Near(trainer.Situation.PlayerStart, trainer.PlayerPosition) && Near(trainer.Situation.PartnerStart, partner) && Near(trainer.Situation.OpponentAStart, opponentA) && Near(trainer.Situation.OpponentBStart, opponentB), branch + " retains all four positions");
                Check(Distance(trainer.PlayerPosition, route.ReceivePosition) <= DoublesRallyModel.RacketReach, branch + " received within reach");
                Check(trainer.Exchange == null && trainer.PositionReport == null && !trainer.HintUsed && !Line("Opponent return").enabled, branch + " prior answers cleared");
                Eye(branch + " next decision");
            }
            trainer.ResetRally(); var original = DoublesSituationLesson.GetSituation(scenario);
            Check(trainer.ShotNumber == 1 && trainer.CurrentStage == Stage.Incoming && Near(trainer.Situation.Contact, original.Contact) && Near(trainer.PlayerPosition, original.PlayerStart), "reset returns to selected opening");
        }
        Check(openings == 9 && completedReturns == 27, "nine openings each receive three real returns");
        trainer.LoadSituation(0); Decision(); trainer.ChooseShot(Shot.Clear);
        RecoverTo(new Vector3(-6.5f, DoublesRecoveryLesson.Floor, 2.8f));
        var sameSituation = trainer.Situation; var sameExchange = trainer.Exchange; var sameResponse = trainer.Response;
        Check(trainer.ConfirmRecovery(), "poor recovery starts real reply");
        Check(!trainer.PositionReport.Reachable && trainer.PositionReport.TimeMargin < -.1f, "far corner truly unreachable");
        Check(!Receive(true) && trainer.CurrentStage == Stage.RallyEnded && trainer.ShotNumber == 1, "full-speed steering cannot rescue unreachable reply");
        trainer.RetryRecovery();
        Check(trainer.CurrentStage == Stage.RecoveryChoice && trainer.Situation == sameSituation && trainer.Exchange == sameExchange && trainer.Response == sameResponse && !trainer.HintUsed, "retry keeps failed-shot context");
        RecoverTo(trainer.Exchange.RecommendedPosition); Check(trainer.ConfirmRecovery() && Receive(true), "corrected recovery succeeds");
        trainer.LoadSituation(2); Decision(); Press(Key.Digit1);
        Check(trainer.CurrentStage == Stage.Outgoing && trainer.Response.Shot == Shot.Lift, "actual digit key selects contextual shot");
        Vector3 beforeMove = trainer.PlayerPosition; trainer.MoveRecovery(Vector2.up * .25f, .1f);
        Check(Mathf.Abs(trainer.PlayerPosition.x - beforeMove.x - .075f) < Epsilon, "precise movement retains input magnitude");
        beforeMove = trainer.PlayerPosition; trainer.MoveRecovery(Vector2.right, 100f);
        Check(Mathf.Abs(trainer.PlayerPosition.z - beforeMove.z + .75f) < Epsilon, "large time input cannot teleport");
        for (int i = 0; i < 40; i++) trainer.MoveRecovery(new Vector2(1, 1), .25f);
        Check(Mathf.Abs(trainer.PlayerPosition.x + .35f) < Epsilon && Mathf.Abs(trainer.PlayerPosition.z + 2.9f) < Epsilon, "front and right boundaries");
        for (int i = 0; i < 40; i++) trainer.MoveRecovery(new Vector2(-1, -1), .25f);
        Check(Mathf.Abs(trainer.PlayerPosition.x + 6.55f) < Epsilon && Mathf.Abs(trainer.PlayerPosition.z - 2.9f) < Epsilon, "back and left boundaries");
        trainer.TogglePause(); beforeMove = trainer.PlayerPosition; trainer.MoveRecovery(Vector2.up, .25f);
        Check(Near(trainer.PlayerPosition, beforeMove) && !trainer.ConfirmRecovery(), "pause blocks movement and confirmation");
        Press(Key.R); Check(!trainer.IsPaused && trainer.CurrentStage == Stage.Incoming && trainer.Situation.Index == 2 && trainer.ShotNumber == 1, "R resets original opening");
        Press(Key.N); Check(trainer.Situation.Index == 0 && trainer.CurrentStage == Stage.Incoming, "N wraps openings");
        Transform host = trainer.transform;
        host.SetPositionAndRotation(new Vector3(3, 2, -4), Quaternion.Euler(5, 42, 3)); host.localScale = new Vector3(1.2f, .8f, 1.5f);
        Invoke(trainer, "LateUpdate"); Eye("transformed court");
        host.SetPositionAndRotation(Vector3.zero, Quaternion.identity); host.localScale = Vector3.one;
        Vector3 originalPosition = Get<Vector3>(trainer, "originalCameraPosition"); Quaternion originalRotation = Get<Quaternion>(trainer, "originalCameraRotation");
        float originalFov = Get<float>(trainer, "originalFieldOfView"); trainer.enabled = false;
        Check(Near(Camera.main.transform.position, originalPosition) && Quaternion.Angle(Camera.main.transform.rotation, originalRotation) < .01f && Mathf.Abs(Camera.main.fieldOfView - originalFov) < Epsilon, "disable restores camera");
        Check(!host.Find("Recovery Training Visuals").gameObject.activeSelf, "disable hides visuals");
        trainer.enabled = true; Invoke(trainer, "LateUpdate"); Eye("reenabled");
        InputSystem.RemoveDevice(keyboard); InputSystem.RemoveDevice(mouse);
        yield return null;
        Debug.Log("CONTINUOUS RALLY VALIDATION: " + checks + " checks; successful timed returns=" + completedReturns + "; runtime errors=" + failed + "; separate editor search errors=" + editorSearchErrors);
        ContinuousRallySmoke.Finish(failed ? 1 : 0);
    }
    void Capture(string filename)
    {
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
        Camera camera = Camera.main;
        RenderTexture oldTarget = camera.targetTexture, oldActive = RenderTexture.active; Rect oldRect = camera.rect;
        var texture = new RenderTexture(1280, 720, 24); var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = texture; camera.rect = new Rect(0, 0, 1, 1); camera.Render(); RenderTexture.active = texture;
            pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); pixels.Apply();
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../Logs/RallyValidation"));
            Directory.CreateDirectory(folder); File.WriteAllBytes(Path.Combine(folder, filename), pixels.EncodeToPNG());
            Debug.Log("CONTINUOUS RALLY SNAPSHOT: " + Path.Combine(folder, filename) + " (camera only; no IMGUI)");
        }
        catch (Exception exception) { Debug.LogWarning("CONTINUOUS RALLY SNAPSHOT unavailable: " + exception.Message); }
        finally { camera.targetTexture = oldTarget; camera.rect = oldRect; RenderTexture.active = oldActive; Destroy(texture); Destroy(pixels); }
    }
}
