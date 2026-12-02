using System.Collections.Generic;
using UnityEngine;

// Builds a ragdoll copy of a player's body (same costume, same pose) at runtime, so dead players
// flop over or get thrown by an explosion. Every machine builds its own copy (not networked).
public static class PlayerRagdoll
{
    private struct Part
    {
        public string Bone, Parent, Child;
        public float Mass;
        public int Shape;   // 0 capsule (to child), 1 box (torso), 2 sphere (head)
    }

    private static readonly Part[] Parts =
    {
        new Part { Bone = "Hips",          Parent = null,           Child = "Spine",         Mass = 12f, Shape = 1 },
        new Part { Bone = "Spine",         Parent = "Hips",         Child = "Neck",          Mass = 10f, Shape = 1 },
        new Part { Bone = "Head",          Parent = "Spine",        Child = null,            Mass = 4f,  Shape = 2 },
        new Part { Bone = "LeftUpperArm",  Parent = "Spine",        Child = "LeftLowerArm",  Mass = 2.5f },
        new Part { Bone = "LeftLowerArm",  Parent = "LeftUpperArm", Child = "LeftHand",      Mass = 2f },
        new Part { Bone = "RightUpperArm", Parent = "Spine",        Child = "RightLowerArm", Mass = 2.5f },
        new Part { Bone = "RightLowerArm", Parent = "RightUpperArm",Child = "RightHand",     Mass = 2f },
        new Part { Bone = "LeftUpperLeg",  Parent = "Hips",         Child = "LeftLowerLeg",  Mass = 6f },
        new Part { Bone = "LeftLowerLeg",  Parent = "LeftUpperLeg", Child = "LeftFoot",      Mass = 4f },
        new Part { Bone = "RightUpperLeg", Parent = "Hips",         Child = "RightLowerLeg", Mass = 6f },
        new Part { Bone = "RightLowerLeg", Parent = "RightUpperLeg",Child = "RightFoot",     Mass = 4f },
    };

    // body: the player's visual model (the "Player" child with the rig). velocity: initial push (m/s).
    public static GameObject Spawn(GameObject body, Vector3 velocity)
    {
        var copy = Object.Instantiate(body, body.transform.position, body.transform.rotation);
        copy.name = body.name + " (Ragdoll)";
        copy.transform.localScale = body.transform.lossyScale;
        foreach (var a in copy.GetComponentsInChildren<Animator>(true)) a.enabled = false;
        foreach (var r in copy.GetComponentsInChildren<Renderer>(true))
        {
            r.enabled = true;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (r is SkinnedMeshRenderer s) s.updateWhenOffscreen = true;
        }

        // Same pose as the body right now.
        var src = Index(body.transform);
        var dst = Index(copy.transform);
        foreach (var kv in dst)
            if (src.TryGetValue(kv.Key, out var s)) kv.Value.SetLocalPositionAndRotation(s.localPosition, s.localRotation);

        var bodies = new Dictionary<string, Rigidbody>();
        foreach (var p in Parts)
        {
            if (!dst.TryGetValue(p.Bone, out var bone)) continue;
            var rb = bone.gameObject.AddComponent<Rigidbody>();
            rb.mass = p.Mass;
            rb.linearDamping = 0.1f;
            rb.angularDamping = 0.6f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            AddCollider(bone, p, dst);
            bodies[p.Bone] = rb;

            if (p.Parent != null && bodies.TryGetValue(p.Parent, out var parentBody))
            {
                var j = bone.gameObject.AddComponent<CharacterJoint>();
                j.connectedBody = parentBody;
                j.enableProjection = true;
                j.lowTwistLimit = new SoftJointLimit { limit = -25f };
                j.highTwistLimit = new SoftJointLimit { limit = 35f };
                j.swing1Limit = new SoftJointLimit { limit = p.Shape == 2 ? 30f : 50f };
                j.swing2Limit = new SoftJointLimit { limit = p.Shape == 2 ? 30f : 40f };
            }
        }
        foreach (var rb in bodies.Values)
        {
            rb.linearVelocity = velocity;
            rb.angularVelocity = Random.insideUnitSphere * velocity.magnitude * 0.3f;
        }
        return copy;
    }

    private static void AddCollider(Transform bone, Part p, Dictionary<string, Transform> bones)
    {
        float scale = Mathf.Max(0.01f, bone.lossyScale.x);
        if (p.Shape == 2)
        {
            var s = bone.gameObject.AddComponent<SphereCollider>();
            s.radius = 0.12f / scale;
            s.center = new Vector3(0f, 0.08f / scale, 0f);
            return;
        }
        Vector3 toChild = Vector3.up * (0.25f / scale);
        if (p.Child != null && bones.TryGetValue(p.Child, out var child))
            toChild = bone.InverseTransformPoint(child.position);
        if (p.Shape == 1)
        {
            var b = bone.gameObject.AddComponent<BoxCollider>();
            float len = toChild.magnitude;
            b.center = toChild * 0.5f;
            b.size = new Vector3(0.32f / scale, Mathf.Max(len, 0.12f / scale), 0.2f / scale);
            return;
        }
        var c = bone.gameObject.AddComponent<CapsuleCollider>();
        var a = new Vector3(Mathf.Abs(toChild.x), Mathf.Abs(toChild.y), Mathf.Abs(toChild.z));
        c.direction = a.x > a.y && a.x > a.z ? 0 : a.y > a.z ? 1 : 2;
        c.center = toChild * 0.5f;
        c.height = toChild.magnitude;
        c.radius = (p.Mass > 3f ? 0.07f : 0.05f) / scale;
    }

    private static Dictionary<string, Transform> Index(Transform root)
    {
        var d = new Dictionary<string, Transform>();
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (!d.ContainsKey(t.name)) d[t.name] = t;
        return d;
    }
}
