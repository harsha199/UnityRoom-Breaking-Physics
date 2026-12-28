using UnityEngine;

namespace RageRoom.EditorTools
{
    /// <summary>
    /// Move a loose item that was stood inside something to where it touches nothing and still rests on something: first
    /// out along the shortest way, and when that only drives it into something else (a slot, a shelf) or off its support,
    /// to the nearest such spot up or sideways.
    /// </summary>
    public static class Unstuck
    {
        const int Passes = 12;
        const float Step = 0.01f, Furthest = 1.2f, Ignored = 0.005f;

        static readonly Collider[] Near = new Collider[64];
        static readonly Vector3[] Ways =
        {
            Vector3.up, Vector3.right, Vector3.left, Vector3.forward, Vector3.back,
            new Vector3(1f, 1f, 0f), new Vector3(-1f, 1f, 0f), new Vector3(0f, 1f, 1f), new Vector3(0f, 1f, -1f),
        };

        /// <summary>False when there is no clear spot nearby; the item is then left where it was.</summary>
        public static bool Clear(Rigidbody body)
        {
            Vector3 start = body.transform.position;
            for (int pass = 0; pass <= Passes; pass++)
            {
                Vector3 push = Deepest(body);
                if (push == Vector3.zero)
                {
                    if (Resting.OnSomething(body.transform)) return true;
                    break; // clear, but in the air: look around the start instead
                }
                Move(body, body.transform.position + push);
            }
            for (float far = Step; far <= Furthest; far += Step)
                for (int i = 0; i < Ways.Length; i++)
                {
                    Move(body, start + Ways[i].normalized * far);
                    if (Deepest(body) == Vector3.zero && Resting.OnSomething(body.transform)) return true;
                }
            Move(body, start);
            return false;
        }

        static void Move(Rigidbody body, Vector3 to)
        {
            body.transform.position = to;
            Physics.SyncTransforms();
        }

        /// <summary>The way out of the deepest overlap, or zero when the item touches nothing.</summary>
        public static Vector3 Deepest(Rigidbody body)
        {
            Vector3 push = Vector3.zero;
            foreach (Collider mine in body.GetComponentsInChildren<Collider>())
            {
                if (!mine.enabled || mine.isTrigger) continue;
                int found = Physics.OverlapBoxNonAlloc(mine.bounds.center, mine.bounds.extents, Near, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < found; i++)
                {
                    Collider other = Near[i];
                    if (other.transform.IsChildOf(body.transform)) continue;
                    if (Physics.ComputePenetration(mine, mine.transform.position, mine.transform.rotation,
                            other, other.transform.position, other.transform.rotation, out Vector3 way, out float depth)
                        && depth > Ignored && depth + 0.002f > push.magnitude)
                        push = way * (depth + 0.002f);
                }
            }
            return push;
        }
    }
}
