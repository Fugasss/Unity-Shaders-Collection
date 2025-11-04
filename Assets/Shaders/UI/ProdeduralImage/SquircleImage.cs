using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEngine.UI
{
    [CustomEditor(typeof(SquircleImage),  true)]
    public class SquircleImageEditor : ImageEditor
    {
        public override void OnInspectorGUI()
        {
            base.OnInspectorGUI();
            
            serializedObject.Update();

            AddProperty("roundness");
            AddProperty("segmentsPerCorner");
            
            AddProperty("radiusTopLeft");
            AddProperty("radiusTopRight");
            AddProperty("radiusBottomRight");
            AddProperty("radiusBottomLeft");
            
            
            serializedObject.ApplyModifiedProperties();
        }

        private void AddProperty(string propertyName)
        {
            var prop =  serializedObject.FindProperty(propertyName);
            EditorGUILayout.PropertyField(prop);
            
        }
    }
    
    [AddComponentMenu("UI/Squircle Image")]
public class SquircleImage : Image
{
    [Header("Superellipse / Squircle Settings")]
    [Tooltip("Superellipse exponent n. n = 2 -> ellipse-like; larger n -> squarer. Must be > 0.")]
    public float roundness = 2f; // n

    [Tooltip("How many sample points per corner (the corner cubic is sampled into this many intervals).")]
    [Range(1, 64)]
    public int segmentsPerCorner = 8;

    public float radiusTopLeft = 0f;
    public float radiusTopRight = 0f;
    public float radiusBottomRight = 0f;
    public float radiusBottomLeft = 0f;

    // Safety clamps
    const float kMinRoundness = 0.01f;

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        // Validate / clamp inputs
        float n = Mathf.Max(roundness, kMinRoundness);
        int seg = Mathf.Max(1, segmentsPerCorner);

        Rect rect = GetPixelAdjustedRect();
        float xMin = rect.xMin;
        float xMax = rect.xMax;
        float yMin = rect.yMin;
        float yMax = rect.yMax;
        float width = rect.width;
        float height = rect.height;

        // Clamp radii so they fit inside rectangle halves
        Vector2 tl = radiusTopLeft * Vector2.one;
        Vector2 tr = radiusTopRight * Vector2.one;
        Vector2 br = radiusBottomRight * Vector2.one;
        Vector2 bl = radiusBottomLeft * Vector2.one;

        float halfW = width * 0.5f;
        float halfH = height * 0.5f;

        // More robust clamping: ensure sum of opposite radii <= dimension
        float clampX = Mathf.Max(0.0001f, Mathf.Min(halfH, halfW));
        float clampY = Mathf.Max(0.0001f, Mathf.Min(halfH, halfW));

        tl.x = Mathf.Clamp(tl.x, 0f, clampX);
        tr.x = Mathf.Clamp(tr.x, 0f, clampX);
        br.x = Mathf.Clamp(br.x, 0f, clampX);
        bl.x = Mathf.Clamp(bl.x, 0f, clampX);

        tl.y = Mathf.Clamp(tl.y, 0f, clampY);
        tr.y = Mathf.Clamp(tr.y, 0f, clampY);
        br.y = Mathf.Clamp(br.y, 0f, clampY);
        bl.y = Mathf.Clamp(bl.y, 0f, clampY);

        // Ensure adjacent radii sums do not exceed edges:
        // top: tl.x + tr.x <= width
        if (tl.x + tr.x > width)
        {
            float scale = width / (tl.x + tr.x);
            tl.x *= scale;
            tr.x *= scale;
        }
        if (bl.x + br.x > width)
        {
            float scale = width / (bl.x + br.x);
            bl.x *= scale;
            br.x *= scale;
        }
        if (tl.y + bl.y > height)
        {
            float scale = height / (tl.y + bl.y);
            tl.y *= scale;
            bl.y *= scale;
        }
        if (tr.y + br.y > height)
        {
            float scale = height / (tr.y + br.y);
            tr.y *= scale;
            br.y *= scale;
        }

        // Precompute corner centers (inner corner centers where arcs are anchored)
        Vector2 centerTL = new Vector2(xMin + tl.x, yMax - tl.y);
        Vector2 centerTR = new Vector2(xMax - tr.x, yMax - tr.y);
        Vector2 centerBR = new Vector2(xMax - br.x, yMin + br.y);
        Vector2 centerBL = new Vector2(xMin + bl.x, yMin + bl.y);

        // Make outer boundary point list (CCW) by:
        // 1) top edge from (xMin+tl.x, yMax) to (xMax-tr.x, yMax)
        // 2) top-right corner (top -> right) sampled
        // 3) right edge from (xMax, yMax-tr.y) to (xMax, yMin+br.y)
        // 4) bottom-right corner (right -> bottom) sampled
        // 5) bottom edge from (xMax-br.x, yMin) to (xMin+bl.x, yMin)
        // 6) bottom-left corner (bottom -> left) sampled
        // 7) left edge from (xMin, yMin+bl.y) to (xMin, yMax-tl.y)
        // 8) top-left corner (left -> top) sampled

        List<Vector2> outer = new List<Vector2>();

        // Helper: add straight point if edges exist
        outer.Add(new Vector2(xMin + tl.x, yMax));           // top-left top point
        outer.Add(new Vector2(xMax - tr.x, yMax));           // top-right top point

        // Sample top-right corner: param mapping pos = center + ( +x, +y ), t: pi/2 -> 0 (top -> right)
        SampleCornerBezier(outer, centerTR, tr.x, tr.y, n, Mathf.PI / 2f, 0f, seg, +1f, +1f);

        // Right edge straight points
        outer.Add(new Vector2(xMax, yMax - tr.y));          // top-right right point
        outer.Add(new Vector2(xMax, yMin + br.y));          // bottom-right right point

        // Sample bottom-right corner: pos = center + (+x, -y), t: 0 -> pi/2 (right -> bottom)
        SampleCornerBezier(outer, centerBR, br.x, br.y, n, 0f, Mathf.PI / 2f, seg, +1f, -1f);

        // Bottom edge straight points
        outer.Add(new Vector2(xMax - br.x, yMin));          // bottom-right bottom point
        outer.Add(new Vector2(xMin + bl.x, yMin));          // bottom-left bottom point

        // Sample bottom-left corner: pos = center + (-x, -y), t: pi/2 -> 0 (bottom -> left)
        SampleCornerBezier(outer, centerBL, bl.x, bl.y, n, Mathf.PI / 2f, 0f, seg, -1f, -1f);

        // Left edge straight points
        outer.Add(new Vector2(xMin, yMin + bl.y));          // bottom-left left point
        outer.Add(new Vector2(xMin, yMax - tl.y));          // top-left left point

        // Sample top-left corner: pos = center + (-x, +y), t: 0 -> pi/2 (left -> top)
        SampleCornerBezier(outer, centerTL, tl.x, tl.y, n, 0f, Mathf.PI / 2f, seg, -1f, +1f);

        // Remove consecutive duplicates (could happen for zero radius)
        for (int i = outer.Count - 1; i > 0; --i)
        {
            if (Vector2.Distance(outer[i], outer[i - 1]) < 1e-6f)
                outer.RemoveAt(i);
        }
        // Also ensure first != last
        if (outer.Count > 1 && Vector2.Distance(outer[0], outer[outer.Count - 1]) < 1e-6f)
            outer.RemoveAt(outer.Count - 1);

        // Build mesh: center vertex + outer fan
        Vector2 center = rect.center;
        Color32 col = color;

        // Add center
        vh.AddVert(center, col, new Vector2(0.5f, 0.5f));

        // Add outer verts (and UVs)
        for (int i = 0; i < outer.Count; ++i)
        {
            Vector2 p = outer[i];
            // uv in 0..1 relative to rect
            Vector2 uv = new Vector2((p.x - xMin) / width, (p.y - yMin) / height);
            vh.AddVert(p, col, uv);
        }

        // Add triangles (triangle fan)
        int outerCount = outer.Count;
        if (outerCount >= 2)
        {
            for (int i = 0; i < outerCount; ++i)
            {
                int i0 = 0;                 // center
                int i1 = 1 + i;             // current outer
                int i2 = 1 + ((i + 1) % outerCount); // next outer (wrap)
                vh.AddTriangle(i0, i1, i2);
            }
        }
    }

    /// <summary>
    /// Samples a single cubic Bezier approximation of the quarter-superellipse for one corner
    /// and appends sampled points to 'dest' in the order requested.
    /// 
    /// Mapping signs are applied by signX/signY. tStart->tEnd defines direction.
    /// </summary>
    static void SampleCornerBezier(List<Vector2> dest, Vector2 center, float a, float b, float n,
                                   float tStart, float tEnd, int segments, float signX, float signY)
    {
        // If radius is zero (degenerate), then no arc points (but we may still want endpoint which are already added)
        if (a <= 0f && b <= 0f)
            return;

        // Clamp n
        float nn = Mathf.Max(n, 0.0001f);
        float dt = tEnd - tStart; // typically ±PI/2

        // endpoint param positions in corner-local coords (first quadrant param)
        // r(t) = ( a * cos^{2/n}(t), b * sin^{2/n}(t) )
        System.Func<float, Vector2> rFunc = (t) =>
        {
            float c = Mathf.Cos(t);
            float s = Mathf.Sin(t);
            // for t in [0, pi/2] c and s >= 0
            float cx = Mathf.Pow(Mathf.Max(0f, c), 2f / nn) * a;
            float sy = Mathf.Pow(Mathf.Max(0f, s), 2f / nn) * b;
            return new Vector2(cx, sy);
        };

        // derivative r'(t):
        // dx/dt = - a * (2/n) * sin(t) * cos^(2/n - 1)(t)
        // dy/dt =   b * (2/n) * cos(t) * sin^(2/n - 1)(t)
        System.Func<float, Vector2> drFunc = (t) =>
        {
            float c = Mathf.Cos(t);
            float s = Mathf.Sin(t);
            // Avoid negative powers when c/s ~ 0. Use max(epsilon).
            float eps = 1e-6f;
            float cPow = Mathf.Pow(Mathf.Max(eps, c), 2f / nn - 1f);
            float sPow = Mathf.Pow(Mathf.Max(eps, s), 2f / nn - 1f);

            float dxdt = -a * (2f / nn) * s * cPow;
            float dydt =  b * (2f / nn) * c * sPow;
            return new Vector2(dxdt, dydt);
        };

        // endpoints in local corner coordinates
        Vector2 r0 = rFunc(tStart);
        Vector2 r1 = rFunc(tEnd);
        Vector2 dr0 = drFunc(tStart);
        Vector2 dr1 = drFunc(tEnd);

        // Map to world positions and derivatives by signX/signY
        Vector2 P0 = center + new Vector2(signX * r0.x, signY * r0.y);
        Vector2 P3 = center + new Vector2(signX * r1.x, signY * r1.y);

        Vector2 dP0 = new Vector2(signX * dr0.x, signY * dr0.y);
        Vector2 dP1 = new Vector2(signX * dr1.x, signY * dr1.y);

        // Bezier control points using Hermite-style derivative matching
        // P1 = P0 + dP0 * (dt/3)
        // P2 = P3 - dP1 * (dt/3)
        Vector2 P1 = P0 + dP0 * (dt / 3f);
        Vector2 P2 = P3 - dP1 * (dt / 3f);

        // Sample cubic Bezier B(u) at u in [0..1]. We'll sample segments intervals (segments steps).
        // We will append the sampled points except possibly the first point (to avoid duplicates),
        // but the caller will deduplicate successive duplicates afterwards.
        int steps = Mathf.Max(1, segments);
        for (int i = 0; i <= steps; ++i)
        {
            float u = (float)i / (float)steps;
            float uu = u * u;
            float uuu = uu * u;
            float omu = 1f - u;
            float omu2 = omu * omu;
            float omu3 = omu2 * omu;

            Vector2 B = P0 * omu3
                        + 3f * P1 * (u * omu2)
                        + 3f * P2 * (uu * omu)
                        + P3 * uuu;
            // Append
            dest.Add(B);
        }
    }
}
}