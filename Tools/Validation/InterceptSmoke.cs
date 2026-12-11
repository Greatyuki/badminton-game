using System;
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Shot = DoublesSituationLesson.Shot;
using Model = DoublesInterceptModel;

[InitializeOnLoad]
public static class InterceptSmoke
{
    static InterceptSmoke()
    {
        EditorApplication.playModeStateChanged += state => {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool("InterceptSmoke", false))
                new GameObject("Intercept validation").AddComponent<InterceptSmokeDriver>();
        };
    }
    public static void Run()
    {
        if (!Application.dataPath.Replace('\\', '/').Contains("/Temp/InterceptValidationProject/")) throw new Exception("Isolated project required");
        EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        SessionState.SetBool("InterceptSmoke", true);
        var window = EditorWindow.GetWindow(typeof(Editor).Assembly.GetType("UnityEditor.GameView"));
        window.position = new Rect(0, 0, 1280, 746);
        EditorApplication.EnterPlaymode();
    }
}
public sealed class InterceptSmokeDriver : MonoBehaviour
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    TacticalShotTrainer trainer;
    int checks, errors, searchErrors, branches;
    bool completed;
    float deadline;
    void OnEnable() { deadline = Time.realtimeSinceStartup + 180; Application.logMessageReceived += OnLog; }
    void OnDisable() => Application.logMessageReceived -= OnLog;
    void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Exception && stack.Contains("UnityEditor.Search.SearchDatabase") && stack.Contains("IndexationOnStartup")) { searchErrors++; return; }
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++;
    }
    void Update()
    {
        if (!completed && Time.realtimeSinceStartup > deadline) { Debug.LogError("INTERCEPT TIMEOUT"); EditorApplication.Exit(1); }
    }
    object Call(string name, params object[] args) => typeof(TacticalShotTrainer).GetMethod(name, Private).Invoke(trainer, args);
    T Get<T>(string name) => (T)typeof(TacticalShotTrainer).GetField(name, Private).GetValue(trainer);
    void Set(string name, object value) => typeof(TacticalShotTrainer).GetField(name, Private).SetValue(trainer, value);
    void Check(bool valid, string name) { if (!valid) { completed = true; Debug.LogError("INTERCEPT FAILED: " + name); EditorApplication.Exit(1); throw new Exception(name); } checks++; Debug.Log("INTERCEPT PASS " + name); }
    void FinishFlight() { Set("elapsed", 60f); Call("Update"); }
    void FinishOutgoing() { Set("elapsed", trainer.Exchange.TimeToOpponent + 0.01f); Call("Update"); }
    void FinishReturn() { Set("elapsed", trainer.SelectedReturn.Duration + 0.01f); Call("Update"); }
    void Stand(Vector3 feet) { Set("plannedPosition", feet); Set("hasPlannedPosition", true); }
    IEnumerator Start()
    {
        yield return null;
        trainer = FindFirstObjectByType<TacticalShotTrainer>();
        Check(trainer != null && trainer.Situation != null, "real scene initialized");
        Directory.CreateDirectory("D:/badminton game/Logs/InterceptValidation");
        trainer.FinishWelcome();
        yield return new WaitForSecondsRealtime(0.8f);
        yield return null;
        Check(Get<bool>("welcomeDone"), "welcome hands over to lesson selection");
        Set("configurationStep", 2);
        trainer.ConfigureLesson(DoublesAnalysisLesson.Lesson.ChangeLine, DoublesAnalysisLesson.OpponentStyle.Smash);
        float frozen = Get<float>("elapsed");
        for (int i = 0; i < 5; i++) yield return null;
        Check(Get<float>("elapsed") > frozen, "incoming preview plays once the lesson is chosen");

        // Presentation only: the trail follows real flight frames, the partner is a tinted figure, labels are hidden.
        var visual = Get<ShuttleVisual>("shuttleVisual");
        var trail = (LineRenderer)typeof(ShuttleVisual).GetField("trail", Private).GetValue(visual);
        Check(trail.transform.parent == Get<Transform>("visuals") && visual.transform.parent.Find("Shuttle shadow") != null, "trail and ground shadow are built under the visuals");
        Check(trail.sharedMaterial.shader.name == "Badminton/Glow Additive", "trail uses the additive glow shader");
        Transform partnerFigure = trainer.transform.Find("Tactical Markers/PARTNER/Figure");
        Check(partnerFigure != null && Mathf.Approximately(partnerFigure.localEulerAngles.y, 90f), "partner stands on its marker facing the opponents");
        bool labelsHidden = true;
        foreach (Renderer label in Get<System.Collections.Generic.List<Renderer>>("labelRenderers")) if (label != null && label.enabled) labelsHidden = false;
        Check(labelsHidden && Get<System.Collections.Generic.List<Renderer>>("labelRenderers").Count > 0, "scene text labels are hidden during training");
        Transform leftShoe = Get<Transform>("leftShoe"), rightShoe = Get<Transform>("rightShoe");
        Vector3 leftFoot = trainer.LeftFootPosition;
        Check(leftShoe.gameObject.activeSelf && Vector3.Distance(leftShoe.localPosition, leftFoot + Vector3.up * 0.03f) < 0.001f
            && Vector3.Distance(rightShoe.localPosition, trainer.RightFootPosition + Vector3.up * 0.03f) < 0.001f, "shoes stand on the foot stance");
        bool trailSeen = false;
        float until = Time.realtimeSinceStartup + 3f;
        while (Time.realtimeSinceStartup < until && trainer.CurrentStage == TacticalShotTrainer.Stage.Incoming)
        {
            yield return null;
            if (visual.TrailPoints >= 12 && trail.enabled) { trailSeen = true; break; }
        }
        Check(trailSeen, "trail grows while the incoming ball flies");
        yield return null;
        Capture("08-trail-incoming");

        // 1. The untouched preview ends in the intercept question, not the shot question.
        Vector3 landing = Model.Position(trainer.Situation, Model.LandingT(trainer.Situation));
        FinishFlight();
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Intercept && trainer.Intercept == null && trainer.Response == null,
            "preview hands over to the intercept question");
        Check(Vector3.Distance(Get<Transform>("shuttle").localPosition, landing) < 0.001f, "shuttle rests on its untouched landing");
        Vector3 eye = trainer.transform.TransformPoint(trainer.PlayerPosition + Vector3.up * DoublesSituationLesson.EyeHeight);
        Check(Vector3.Distance(Camera.main.transform.position, eye) < 0.001f, "intercept is planned from the player's eye");
        Call("UpdateEffects");
        Check(Get<LineRenderer>("landingRing").enabled, "untouched landing is ringed during the intercept question");
        yield return new WaitForSecondsRealtime(0.6f);
        yield return null;
        Check(!trail.enabled, "trail fades once the ball stops");
        yield return null;
        Capture("10-intercept");

        // 2. The map selects a position only in our half; the readout follows the planned spot.
        var probe = ScriptableObject.CreateInstance<InterceptMapProbe>();
        probe.trainer = trainer;
        probe.position = new Rect(0, 0, 400, 306);
        probe.Show();
        yield return null; yield return null;
        probe.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = new Vector2(200, 96) });
        Check(!Get<bool>("hasPlannedPosition"), "intercept map ignores the opponent half");
        probe.SendEvent(new Event { type = EventType.MouseDown, button = 0, mousePosition = new Vector2(200, 236) });
        var planned = Get<Vector3>("plannedPosition");
        Check(Get<bool>("hasPlannedPosition") && planned.x < 0f, "intercept map click selects an own-court position");
        Check(DoublesInterceptModel.ZoneName(planned).Length > 0, "planned spot lies in a named zone");
        trainer.ShowInterceptHint();
        Check(trainer.InterceptHintUsed && Get<LineRenderer>("zoneLine").enabled, "hint reveals the best zone of this ball");
        yield return null; yield return null;
        Capture("11-intercept-hint");
        probe.Close();

        // 3. A spot away from the flight is refused with a reason, and nothing is derived.
        trainer.ResetRally();
        FinishFlight();
        Vector3 aside = new Vector3(landing.x, DoublesRecoveryLesson.Floor, landing.z > 0f ? -2.8f : 2.8f);
        Stand(aside);
        trainer.ConfirmIntercept();
        Check(trainer.Intercept == null && trainer.CurrentStage == TacticalShotTrainer.Stage.Intercept
            && trainer.InterceptVerdict == Model.PositionVerdict.Unreachable && trainer.InterceptSummary.Contains("最佳区域"),
            "unreachable spot is refused with the best zone named");
        Check(DoublesRecoveryLesson.IsOurCourt(trainer.PlayerPosition) && Vector3.Distance(trainer.PlayerPosition, aside) < 0.001f,
            "selected spot is applied to the player marker");

        // 4. Pause blocks both movement and confirmation.
        trainer.TogglePause();
        Vector3 beforePause = trainer.PlayerPosition;
        trainer.MoveRecovery(Vector2.up, 0.1f);
        Stand(Model.ReferenceFeet(trainer.Situation.Contact));
        trainer.ConfirmIntercept();
        Check(trainer.IsPaused && trainer.Intercept == null && Vector3.Distance(beforePause, trainer.PlayerPosition) < 0.001f,
            "pause freezes intercept input");
        trainer.TogglePause();

        // 5. The reference spot is accepted, then the flight is replayed to the earned contact.
        Stand(Model.ReferenceFeet(trainer.Situation.Contact));
        trainer.ConfirmIntercept();
        Check(trainer.Intercept != null && trainer.Intercept.Reachable && trainer.CurrentStage == TacticalShotTrainer.Stage.Incoming
            && !Get<LineRenderer>("zoneLine").enabled, "reachable spot starts the replay to the earned contact");
        Check(Vector3.Distance(trainer.Situation.Contact, trainer.Intercept.Contact) < 0.00001f
            && Vector3.Distance(trainer.Situation.PlayerStart, trainer.PlayerPosition) < 0.00001f, "situation is rebuilt on the actual contact and feet");
        Check(trainer.InterceptVerdict == Model.JudgePosition(Get<DoublesSituationLesson.Situation>("interceptSource"), trainer.Intercept)
            && trainer.InterceptSummary.Length > 0, "verdict and summary describe the intercept");
        FinishFlight();
        Check(Vector3.Distance(leftShoe.localPosition, trainer.LeftFootPosition + Vector3.up * 0.03f) < 0.001f
            && Vector3.Distance(leftShoe.localPosition, leftFoot) > 0.01f, "shoes follow the contact foot pose");
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.ShotChoice, "replay ends at the shot question");
        yield return null; yield return null;
        Capture("12-shot");

        // 6. The shot is judged from the contact class before anything is launched.
        Model.ContactClass contactClass = Model.Classify(trainer.Intercept);
        Shot best = Model.BestShot(contactClass);
        Check(Array.IndexOf(trainer.Situation.Options, best) >= 0, "preferred shot is offered at this contact");
        foreach (Shot shot in trainer.Situation.Options)
        {
            Call("EnterShotChoice");
            Call("SelectShotOption", Array.IndexOf(trainer.Situation.Options, shot));
            if (Get<bool>("awaitingDirection")) Call("SelectShotDirection", 0);
            int rank = Model.Rank(contactClass, shot);
            Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Verdict && trainer.Exchange != null,
                "shot " + shot + " ends in a verdict");
            Check(trainer.ShotApproved == (rank == 0)
                && trainer.ShotJudgementTitle == (rank == 0 ? "认可" : rank == 1 ? "可行，但有更好选择" : "不建议")
                && trainer.ShotJudgement.Length > 0, "shot " + shot + " is ranked " + rank);
            if (shot == best) { yield return null; yield return null; Capture("13-verdict"); }
        }
        Call("EnterShotChoice");
        Call("SelectShotOption", Array.IndexOf(trainer.Situation.Options, best));
        if (Get<bool>("awaitingDirection")) Call("SelectShotDirection", 0);

        // 7. Re-taking the intercept from the verdict restores the original incoming ball.
        trainer.RetryIntercept();
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Intercept && trainer.Intercept == null && trainer.Response == null
            && trainer.Exchange == null && !trainer.InterceptHintUsed, "retry returns to a clean intercept question");
        Stand(Model.ReferenceFeet(trainer.Situation.Contact));
        trainer.ConfirmIntercept();
        FinishFlight();
        Call("SelectShotOption", Array.IndexOf(trainer.Situation.Options, best));
        if (Get<bool>("awaitingDirection")) Call("SelectShotDirection", 0);
        trainer.ContinueFromVerdict();
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Outgoing, "verdict continues into the outgoing flight");
        Call("UpdateEffects");
        Check(Get<LineRenderer>("hitRing").enabled, "contact flash shows where the shot was hit");
        trailSeen = false;
        until = Time.realtimeSinceStartup + 3f;
        while (Time.realtimeSinceStartup < until && trainer.CurrentStage == TacticalShotTrainer.Stage.Outgoing)
        {
            yield return null;
            // The outgoing flight lasts well under a second, so only a handful of samples fit.
            if (visual.TrailPoints >= 4 && trail.enabled) { trailSeen = true; break; }
        }
        Check(trailSeen && Get<LineRenderer>("landingRing").enabled == false, "trail follows the outgoing ball without the landing ring");
        yield return null;
        Capture("16-trail-outgoing");

        // 8. Reset during the intercept restarts with the untouched preview.
        Stand(Model.ReferenceFeet(trainer.Situation.Contact));
        trainer.ResetRally();
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Incoming && trainer.Intercept == null
            && Get<object>("flightMode").ToString() == "Preview" && !Get<bool>("hasPlannedPosition"), "reset restores the untouched preview");
        FinishFlight();
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Intercept, "reset preview reaches the intercept question again");

        // 9. Every lesson, from the intercept through to the next shot.
        for (int lesson = 0; lesson < 5; lesson++)
        for (int opponent = 0; opponent < 3; opponent++)
        {
            trainer.ConfigureLesson((DoublesAnalysisLesson.Lesson)lesson, (DoublesAnalysisLesson.OpponentStyle)opponent);
            FinishFlight();
            bool serve = DoublesAnalysisLesson.IsServe(trainer.SelectedLesson, trainer.ShotNumber);
            Check(trainer.CurrentStage == (serve ? TacticalShotTrainer.Stage.ShotChoice : TacticalShotTrainer.Stage.Intercept),
                "lesson " + lesson + " opponent " + opponent + " reaches its first question");
            if (!serve)
            {
                Stand(Model.ReferenceFeet(trainer.Situation.Contact));
                trainer.ConfirmIntercept();
                Check(trainer.Intercept != null && trainer.Intercept.Reachable, "lesson " + lesson + " reference spot is reachable");
                FinishFlight();
                Check(trainer.CurrentStage == TacticalShotTrainer.Stage.ShotChoice, "lesson " + lesson + " replay reaches the shot question");
            }
            var options = trainer.Situation.Options;
            for (int i = 0; i < options.Length; i++)
            {
                Call("EnterShotChoice");
                Call("SelectShotOption", i);
                if (Get<bool>("awaitingDirection")) Call("SelectShotDirection", (lesson + i) % 3);
                // An offered shot the evaluator refuses keeps the question open with its reason.
                if (trainer.CurrentStage == TacticalShotTrainer.Stage.ShotChoice)
                {
                    Check(serve && i > 0, "lesson " + lesson + " option " + i + " is refused only for a serve");
                    continue;
                }
                Check(trainer.CurrentStage == (serve ? TacticalShotTrainer.Stage.Outgoing : TacticalShotTrainer.Stage.Verdict),
                    "lesson " + lesson + " option " + i + " is judged or served");
                trainer.ContinueFromVerdict();
                Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Outgoing, "lesson " + lesson + " option " + i + " launches");
                branches++;
            }
            FinishOutgoing();
            Check(!trainer.ConfirmRecovery() && trainer.EditingPartnerPosition, "lesson " + lesson + " asks the player to recover first");
            Check(trainer.ConfirmRecovery() && trainer.CurrentStage == TacticalShotTrainer.Stage.OpponentReturn, "lesson " + lesson + " partner step launches the reply");
            FinishReturn();
            Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Feedback, "lesson " + lesson + " reaches the result");
        }

        // 10. The next shot starts from the recovery position and asks for a new intercept.
        trainer.ConfigureLesson(DoublesAnalysisLesson.Lesson.ChangeLine, DoublesAnalysisLesson.OpponentStyle.Smash);
        FinishFlight();
        Stand(Model.ReferenceFeet(trainer.Situation.Contact));
        trainer.ConfirmIntercept();
        FinishFlight();
        Call("SelectShotOption", Array.IndexOf(trainer.Situation.Options, Model.BestShot(Model.Classify(trainer.Intercept))));
        if (Get<bool>("awaitingDirection")) Call("SelectShotDirection", 0);
        trainer.ContinueFromVerdict();
        FinishOutgoing();
        Vector3 recovered = new Vector3(-3.6f, DoublesRecoveryLesson.Floor, -1.4f);
        Stand(recovered);
        trainer.ConfirmRecovery();
        trainer.ConfirmRecovery();
        FinishReturn();
        int shotBefore = trainer.ShotNumber;
        trainer.ContinueExample();
        Check(trainer.ShotNumber == shotBefore + 1 && trainer.CurrentStage == TacticalShotTrainer.Stage.Incoming
            && Vector3.Distance(trainer.PlayerPosition, recovered) < 0.001f, "next shot shows its incoming ball from the chosen recovery position");
        FinishFlight();
        Check(trainer.CurrentStage == TacticalShotTrainer.Stage.Intercept && trainer.Intercept == null, "next incoming ball ends in the intercept question");
        yield return null; yield return null;
        Capture("14-next-intercept");

        // 11. The motion demo is available from the derived contact and restores the stage.
        Stand(Model.ReferenceFeet(trainer.Situation.Contact));
        trainer.ConfirmIntercept();
        Check(trainer.Intercept != null && trainer.Intercept.Reachable, "second rally intercept is reachable from the recovery position");
        FinishFlight();
        trainer.ShowShotMotion(trainer.Situation.Options[0]);
        Check(trainer.IsMotionDemo, "motion demo opens from the shot question");
        trainer.CloseMotionDemo();
        Check(!trainer.IsMotionDemo && trainer.CurrentStage == TacticalShotTrainer.Stage.ShotChoice, "closing the demo restores the shot question");

        SetSize(800, 600);
        Call("EnterShotChoice");
        Call("SelectShotOption", 0);
        if (Get<bool>("awaitingDirection")) Call("SelectShotDirection", 0);
        yield return null; yield return null;
        Capture("15-narrow-verdict");
        trainer.TogglePause();
        Debug.Log("INTERCEPT VALIDATION checks=" + checks + " branches=" + branches + " runtimeErrors=" + errors + " editorSearchErrors=" + searchErrors);
        completed = true;
        SessionState.SetBool("InterceptSmoke", false);
        EditorApplication.Exit(errors == 0 ? 0 : 1);
    }
    static void SetSize(int width, int height)
    {
        var assembly=typeof(Editor).Assembly;
        var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var sizesType=assembly.GetType("UnityEditor.GameViewSizes");
        var sizes=typeof(ScriptableSingleton<>).MakeGenericType(sizesType).GetProperty("instance",BindingFlags.Static|BindingFlags.Public).GetValue(null);
        var group=sizesType.GetMethod("GetGroup",flags).Invoke(sizes,new[]{Enum.Parse(assembly.GetType("UnityEditor.GameViewSizeGroupType"),"Standalone")});
        var size=Activator.CreateInstance(assembly.GetType("UnityEditor.GameViewSize"),flags,null,new object[]{Enum.Parse(assembly.GetType("UnityEditor.GameViewSizeType"),"FixedResolution"),width,height,"Intercept check"},null);
        group.GetType().GetMethod("AddCustomSize",flags).Invoke(group,new[]{size});
        int count=(int)group.GetType().GetMethod("GetTotalCount",flags).Invoke(group,null);
        var window=EditorWindow.GetWindow(assembly.GetType("UnityEditor.GameView"));
        window.GetType().GetProperty("selectedSizeIndex",flags).SetValue(window,count-1);
        window.Repaint();
    }
    static void Capture(string name)
    {
        var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var window=EditorWindow.GetWindow(typeof(Editor).Assembly.GetType("UnityEditor.GameView"));
        window.GetType().GetProperty("renderIMGUI",flags).SetValue(window,true);
        var rendered=(RenderTexture)window.GetType().GetMethod("RenderView",flags).Invoke(window,new object[]{new Vector2(Screen.width,Screen.height),false});
        var previous=RenderTexture.active; RenderTexture.active=rendered;
        var image=new Texture2D(rendered.width,rendered.height,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,rendered.width,rendered.height),0,0);
        var pixels=image.GetPixels();
        int lit=0;
        for(int y=0;y<image.height/2;y++) for(int x=0;x<image.width;x++)
        { int a=y*image.width+x,b=(image.height-1-y)*image.width+x; var pixel=pixels[a]; if(pixel.maxColorComponent>0.2f) lit+=2; pixels[a]=pixels[b];pixels[b]=pixel; }
        image.SetPixels(pixels);image.Apply();
        File.WriteAllBytes("D:/badminton game/Logs/InterceptValidation/"+name+".png",image.EncodeToPNG());
        Destroy(image);RenderTexture.active=previous;
        Debug.Log("INTERCEPT CAPTURE "+name+" "+rendered.width+"x"+rendered.height+" brightPixels="+lit);
    }
}

public sealed class InterceptMapProbe : EditorWindow
{
    public TacticalShotTrainer trainer;
    void OnGUI()
    {
        typeof(TacticalShotTrainer).GetMethod("DrawMiniMap",BindingFlags.Instance|BindingFlags.NonPublic)
            .Invoke(trainer,new object[]{new Rect(0,0,400,306)});
    }
}
