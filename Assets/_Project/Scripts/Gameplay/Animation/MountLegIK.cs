using UnityEngine;

namespace Emberfront.Gameplay
{
    /// <summary>
    /// Toy horse legs were rigged with Blender IK: the mounted clips only animate the IK controls
    /// (IKFrontLeg/IKBackLeg + hooves), not the leg bones. Without IK the hooves fly away from the static legs and the
    /// mesh stretches into thin spikes. This solves a two-bone IK per leg after the Animator so legs follow the hooves.
    /// Added at runtime by UnitAnimator when the rig has an "IKFrontLeg.L" bone.
    /// </summary>
    [DisallowMultipleComponent]
    public class MountLegIK : MonoBehaviour
    {
        private struct Leg
        {
            public Transform Root, Mid, Target;
            public Quaternion RootRest, MidRest;
            public Vector3 TipLocal;   // chain tip (IK control head at rest) in Mid space
            public Vector3 AxisLocal;  // knee bend axis in Mid space
            public float LenA, LenB;
        }

        private static readonly string[,] Chains =
        {
            { "FrontUpperLeg.L", "FrontLowerLeg.L", "IKFrontLeg.L", "PoleTarget.L" },
            { "FrontUpperLeg.R", "FrontLowerLeg.R", "IKFrontLeg.R", "PoleTarget.R" },
            { "BackUpperLeg.L", "BackLowerLeg.L", "IKBackLeg.L", "PoleTargetBack.L" },
            { "BackUpperLeg.R", "BackLowerLeg.R", "IKBackLeg.R", "PoleTargetBack.R" },
        };

        private Leg[] _legs;

        public static bool HasIkRig(Transform root) => FindDeep(root, "IKFrontLeg.L") != null;

        private void Awake()
        {
            // Runs on the prefab (rest) pose, before the Animator writes the first frame.
            int n = Chains.GetLength(0);
            var legs = new System.Collections.Generic.List<Leg>(n);
            for (int i = 0; i < n; i++)
            {
                var root = FindDeep(transform, Chains[i, 0]);
                var mid = FindDeep(transform, Chains[i, 1]);
                var target = FindDeep(transform, Chains[i, 2]);
                var pole = FindDeep(transform, Chains[i, 3]);
                if (root == null || mid == null || target == null) continue;

                Vector3 r = root.position, m = mid.position, e = target.position;
                Vector3 axis = Vector3.Cross(r - m, e - m);
                if (axis.sqrMagnitude < 1e-12f && pole != null) axis = Vector3.Cross(r - m, pole.position - m);
                if (axis.sqrMagnitude < 1e-12f) axis = root.right;

                legs.Add(new Leg
                {
                    Root = root, Mid = mid, Target = target,
                    RootRest = root.localRotation, MidRest = mid.localRotation,
                    TipLocal = mid.InverseTransformPoint(e),
                    AxisLocal = mid.InverseTransformDirection(axis.normalized),
                    LenA = Vector3.Distance(r, m), LenB = Vector3.Distance(m, e),
                });
            }
            _legs = legs.ToArray();
        }

        private void LateUpdate()
        {
            if (_legs == null) return;
            for (int i = 0; i < _legs.Length; i++) Solve(ref _legs[i]);
        }

        private static void Solve(ref Leg leg)
        {
            if (leg.LenA < 1e-6f || leg.LenB < 1e-6f) return;
            // Leg bones are not animated by the clips: start every frame from rest so the result does not accumulate.
            leg.Root.localRotation = leg.RootRest;
            leg.Mid.localRotation = leg.MidRest;

            Vector3 r = leg.Root.position, m = leg.Mid.position;
            Vector3 t = leg.Target.position;
            Vector3 tip = leg.Mid.TransformPoint(leg.TipLocal);

            // 1) bend the knee so |tip - root| matches |target - root|
            float a = Vector3.Distance(r, m), b = Vector3.Distance(m, tip);
            float want = Mathf.Clamp(Vector3.Distance(r, t), Mathf.Abs(a - b) + 1e-5f, a + b - 1e-5f);
            float cur = Vector3.Angle(r - m, tip - m);
            float cos = Mathf.Clamp((a * a + b * b - want * want) / (2f * a * b), -1f, 1f);
            float desired = Mathf.Acos(cos) * Mathf.Rad2Deg;
            Vector3 axis = leg.Mid.TransformDirection(leg.AxisLocal);
            leg.Mid.rotation = Quaternion.AngleAxis(desired - cur, axis) * leg.Mid.rotation;

            // 2) swing the whole chain so the tip lands on the target
            tip = leg.Mid.TransformPoint(leg.TipLocal);
            Vector3 from = tip - r, to = t - r;
            if (from.sqrMagnitude > 1e-12f && to.sqrMagnitude > 1e-12f)
                leg.Root.rotation = Quaternion.FromToRotation(from, to) * leg.Root.rotation;
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                var found = FindDeep(parent.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
