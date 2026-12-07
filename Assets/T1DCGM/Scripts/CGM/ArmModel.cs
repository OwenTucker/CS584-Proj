using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace T1DCGM
{
    /// <summary>
    /// The shoulder and elbow set the length of the arm. A touch on its front sets the radius
    /// and locates the rear-outside placement zone. Tracking moves the frame with the fitted size and zone.
    /// Sites use (t, angle): t runs from shoulder (0) to elbow (1), and the angle uses a fixed
    /// rear-outside reference so moving the placement zone does not move saved sites around the arm.
    /// </summary>
    [System.Serializable]
    public class ArmModel
    {
        public Vector3 shoulder;
        public Vector3 elbow;
        public float radius { get; private set; }
        public bool valid;

        // Derived frame
        public Vector3 axis;        // unit, shoulder -> elbow
        public float length;        // shoulder -> elbow distance along the axis
        public Vector3 backDir;     // unit, from the arm centre line toward the rear-outside reference
        public Vector3 outDir;      // unit, perpendicular to axis and backDir, toward the outside of the arm

        const float k_ElbowCreaseOffset = 0.025f; // Estimated distance from the crease to the hinge.
        const float k_ZoneHalfLength = 0.225f;
        const float k_ZoneHalfAngle = 45f;
        const float k_FrontTouchTolerance = 55f;
        const float k_MaxSiteAngleAdjustment = 15f;
        float m_FrontAngle;
        public float ZoneTMin { get; private set; }
        public float ZoneTMax { get; private set; }
        public float ZoneAngleMin { get; private set; }
        public float ZoneAngleMax { get; private set; }
        /// <summary>How far from the skin surface (metres) still counts as touching.</summary>
        public const float ContactTolerance = 0.025f;

        /// <summary>Estimates the centre line when only controller and headset tracking are available.</summary>
        internal string CalibrateFromTouches(Vector3 shoulderTouch, Vector3 elbowCrease, Vector3 torsoForward, Vector3 wrist)
        {
            var touchedAxis = elbowCrease - shoulderTouch;
            var towardCrease = Vector3.ProjectOnPlane(wrist - elbowCrease, touchedAxis);
            // A slightly bent forearm points toward the crease. Use torso forward when
            // the forearm is too straight, or its wrist position is unavailable.
            if (towardCrease.sqrMagnitude < 0.0025f)
                towardCrease = Vector3.ProjectOnPlane(torsoForward, touchedAxis);

            var elbowCentre = elbowCrease - towardCrease.normalized * k_ElbowCreaseOffset;
            return CalibrateAxis(shoulderTouch, elbowCentre, torsoForward);
        }

        /// <summary>Fits the direction and endpoints of the centre line before measuring the surface.</summary>
        internal string CalibrateAxis(Vector3 shoulderCentre, Vector3 elbowCentre, Vector3 torsoForward)
        {
            valid = false;
            var upperArm = elbowCentre - shoulderCentre;
            if (upperArm.sqrMagnitude < 0.15f * 0.15f || upperArm.sqrMagnitude > 0.5f * 0.5f)
                return "Check the shoulder and elbow touches. Press B to restart if needed.";

            var torsoLeft = Vector3.Cross(torsoForward, Vector3.up);
            var rear = Vector3.ProjectOnPlane(-torsoForward, upperArm).normalized;
            var outer = Vector3.ProjectOnPlane(torsoLeft, upperArm).normalized;
            if (rear.sqrMagnitude < 0.01f || outer.sqrMagnitude < 0.01f || Mathf.Abs(Vector3.Dot(rear, outer)) > 0.85f)
                return "Rest your upper arm at your side and record the elbow crease again.";

            UpdateFrame(shoulderCentre, elbowCentre, (rear + outer).normalized, outer);
            m_FrontAngle = AngleOf(-rear);
            return null;
        }

        internal void UpdateFrame(Vector3 shoulderCentre, Vector3 elbowCentre, Vector3 backReference, Vector3 outwardHint)
        {
            shoulder = shoulderCentre;
            elbow = elbowCentre;
            var se = elbow - shoulder;
            length = se.magnitude;
            axis = se / length;
            backDir = Vector3.ProjectOnPlane(backReference, axis).normalized;
            outDir = Vector3.Cross(axis, backDir).normalized;
            if (Vector3.Dot(outDir, outwardHint) < 0f)
                outDir = -outDir;
        }

        internal string CalibrateSurface(Vector3 touch)
        {
            var offset = touch - shoulder;
            float t = Vector3.Dot(offset, axis) / length;
            if (t < 0.25f || t > 0.75f)
                return "Touch the front at the middle point of the upper arm, halfway between your shoulder and elbow.";

            var radial = touch - CentreAt(t);
            float measuredRadius = radial.magnitude;
            if (measuredRadius < 0.02f || measuredRadius > 0.12f)
                return "Touch the skin lightly at the middle point on the front of your upper arm.";

            float frontOffset = Mathf.DeltaAngle(m_FrontAngle, AngleOf(radial));
            if (Mathf.Abs(frontOffset) > k_FrontTouchTolerance)
                return "Touch the front of your upper arm, above the elbow crease.";

            // Zero is halfway between rear and outside. Use the front touch to refine the angle,
            // while keeping the zone inside that rear-outside sector.
            float angle = Mathf.Clamp(frontOffset, -k_MaxSiteAngleAdjustment, k_MaxSiteAngleAdjustment);
            float halfAngle = k_ZoneHalfAngle - Mathf.Abs(angle);
            float halfLength = Mathf.Min(k_ZoneHalfLength, Mathf.Min(t - 0.1f, 0.9f - t));
            radius = measuredRadius;
            ZoneTMin = t - halfLength;
            ZoneTMax = t + halfLength;
            ZoneAngleMin = angle - halfAngle;
            ZoneAngleMax = angle + halfAngle;
            valid = true;
            return null;
        }

        public Vector3 CentreAt(float t) => shoulder + axis * (t * length);

        /// <summary>Signed degrees from the back direction toward the outside of the arm.</summary>
        public float AngleOf(Vector3 radialDir) =>
            Mathf.Atan2(Vector3.Dot(radialDir, outDir), Vector3.Dot(radialDir, backDir)) * Mathf.Rad2Deg;

        public Vector3 DirectionAt(float angle)
        {
            float a = angle * Mathf.Deg2Rad;
            return backDir * Mathf.Cos(a) + outDir * Mathf.Sin(a);
        }

        public Vector3 SurfacePoint(float t, float angle) => CentreAt(t) + DirectionAt(angle) * radius;

        /// <summary>Describes where a world point is relative to the arm.</summary>
        public Placement Locate(Vector3 point)
        {
            var p = new Placement();
            var rel = point - shoulder;
            p.t = Vector3.Dot(rel, axis) / length;
            var radial = Vector3.ProjectOnPlane(rel, axis);
            p.distanceFromCentre = radial.magnitude;
            p.normal = p.distanceFromCentre > 1e-4f ? radial / p.distanceFromCentre : backDir;
            p.angle = AngleOf(p.normal);
            p.surfaceGap = p.distanceFromCentre - radius;
            p.touching = Mathf.Abs(p.surfaceGap) <= ContactTolerance && p.t > -0.1f && p.t < 1.1f;
            float zoneAngle = (ZoneAngleMin + ZoneAngleMax) * 0.5f;
            float zoneHalfAngle = (ZoneAngleMax - ZoneAngleMin) * 0.5f;
            p.inZone = p.t >= ZoneTMin && p.t <= ZoneTMax &&
                Mathf.Abs(Mathf.DeltaAngle(zoneAngle, p.angle)) <= zoneHalfAngle;
            return p;
        }

        /// <summary>Distance along the skin (metres) between two (t, angle) sites.</summary>
        public float SkinDistance(Vector2 a, Vector2 b)
        {
            float along = (a.x - b.x) * length;
            float around = Mathf.DeltaAngle(a.y, b.y) * Mathf.Deg2Rad * radius;
            return Mathf.Sqrt(along * along + around * around);
        }
    }

    public struct Placement
    {
        public float t, angle, distanceFromCentre, surfaceGap;
        public Vector3 normal;
        public bool touching, inZone;
        public Vector2 site => new Vector2(t, angle);
    }

    /// <summary>Previous sensor sites, saved between sessions as (t, angle) pairs so they survive recalibration.</summary>
    public static class SiteHistory
    {
        const string k_Key = "T1DCGM.CgmSites";
        const int k_Max = 6;

        public static List<Vector2> Load()
        {
            var list = new List<Vector2>();
            var raw = PlayerPrefs.GetString(k_Key, "");
            foreach (var entry in raw.Split(';'))
            {
                var parts = entry.Split(',');
                if (parts.Length == 2 &&
                    float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float t) &&
                    float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float a))
                    list.Add(new Vector2(t, a));
            }
            return list;
        }

        public static void Add(Vector2 site)
        {
            var list = Load();
            list.Add(site);
            while (list.Count > k_Max)
                list.RemoveAt(0);
            var parts = new List<string>();
            foreach (var s in list)
                parts.Add(s.x.ToString("0.###", CultureInfo.InvariantCulture) + "," + s.y.ToString("0.#", CultureInfo.InvariantCulture));
            PlayerPrefs.SetString(k_Key, string.Join(";", parts));
            PlayerPrefs.Save();
        }

        public static void Clear()
        {
            PlayerPrefs.DeleteKey(k_Key);
            PlayerPrefs.Save();
        }
    }
}
