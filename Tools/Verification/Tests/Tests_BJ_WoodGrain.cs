using RageRoom.WoodenRoom;
using UnityEngine;

// Turned pictures fixed the beams and broke the upright strips: the grain has to be set piece by piece.
static class BJ_WoodGrain
{
    // A flat standing piece, w wide and h tall, its grain (+v) upright or lying.
    static bool Upright(float w, float h, bool lying)
    {
        var at = new[] { new Vector3(0f, 0f, 0f), new Vector3(w, 0f, 0f), new Vector3(w, h, 0f), new Vector3(0f, h, 0f) };
        var uv = new Vector2[4];
        for (int i = 0; i < 4; i++) uv[i] = lying ? new Vector2(at[i].y, -at[i].x) : new Vector2(at[i].x, at[i].y);
        Vector2[] now = WoodGrain.Align(at, new[] { 0, 2, 1, 0, 3, 2 }, uv);
        Vector2 up = now[3] - now[0];
        return Mathf.Abs(up.y) > Mathf.Abs(up.x);
    }

    [Test] static void BJ_GrainRunsAlongStripsAndUpWalls()
    {
        foreach (bool lying in new[] { false, true })
        {
            T.Check(Upright(0.1f, 2f, lying), $"an upright strip, mapped {(lying ? "lying" : "upright")}: the grain runs up");
            T.Check(!Upright(2f, 0.1f, lying), $"a rail, mapped {(lying ? "lying" : "upright")}: the grain runs along it");
            T.Check(Upright(4f, 3f, lying), $"a wide wall, mapped {(lying ? "lying" : "upright")}: the grain runs up");
        }
    }
}
