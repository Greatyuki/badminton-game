using UnityEngine;

public sealed partial class TacticalShotTrainer
{
    // Decision pause is a planning aid: keep the eyes on the court, with an explicit look-at-ball control.
    private void EnterShotChoice()
    {
        CurrentStage = Stage.ShotChoice;
        awaitingDirection = false;
        elapsed = 0f;
        scroll = Vector2.zero;
        CaptureCheckpoint();
        ObserveCourt();
    }

    public void ObserveCourt()
    {
        lookAtBall = false;
        lookOffset = new Vector2(0f, 8f);
        if (initialized) UpdateView();
    }

    private void DrawReturnRoute()
    {
        returnLine.positionCount = 65;
        for (int i = 0; i < returnLine.positionCount; i++)
            returnLine.SetPosition(i, DoublesRallyModel.Position(returnRoute, i / 64f));
        returnLine.enabled = true;
        DrawCircle(receiveLine, returnRoute.Contact, DoublesAnalysisLesson.ReachRadius(returnRoute));
    }

    private void UpdateOpponentReturn()
    {
        float t = Mathf.Clamp01(elapsed / returnRoute.Duration);
        shuttle.localPosition = DoublesRallyModel.Position(returnRoute, t);
        if (t < 1f) return;
        // Analyze the chosen base, not the user's keyboard speed during playback.
        Feedback = Consequence + "\n" + Instruction;
        CurrentStage = Stage.Feedback;
        ObserveCourt();
        scroll = Vector2.zero;
    }

    private static void DrawCircle(LineRenderer line, Vector3 center, float radius)
    {
        line.positionCount = 49;
        for (int i = 0; i < line.positionCount; i++)
        {
            float angle = i * Mathf.PI * 2f / 48f;
            line.SetPosition(i, new Vector3(center.x + Mathf.Cos(angle) * radius, Ground + 0.012f,
                center.z + Mathf.Sin(angle) * radius));
        }
        line.enabled = true;
    }
}
