using System.Collections.Generic;
using UnityEngine;

namespace RageRoom
{
    /// <summary>A loose thing that isn't breakable (a paper, a scroll, a cup): Reset room puts it back where it lay.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public class ReturnsOnReset : MonoBehaviour
    {
        public static readonly List<ReturnsOnReset> s_all = new List<ReturnsOnReset>();

        Vector3 _position;
        Quaternion _rotation;

        void Awake()
        {
            _position = transform.position;
            _rotation = transform.rotation;
        }

        void OnEnable() => s_all.Add(this);
        void OnDisable() => s_all.Remove(this);

        public void ResetToStart()
        {
            transform.SetPositionAndRotation(_position, _rotation);
            var body = GetComponent<Rigidbody>();
            body.position = _position;
            body.rotation = _rotation;
            if (body.isKinematic) return;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
    }
}
