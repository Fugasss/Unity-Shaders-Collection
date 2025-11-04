using System.Collections.Generic;
using Unity.VectorGraphics;
using UnityEditor;
using UnityEditor.UI;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEngine.UI
{
    [CustomEditor(typeof(SquircleExactImage), true)]
    public class SquircleExactImageEditor : ImageEditor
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
            var prop = serializedObject.FindProperty(propertyName);
            EditorGUILayout.PropertyField(prop);
        }
    }

    [AddComponentMenu("UI/Squircle Exact Image")]
    public class SquircleExactImage : Image
    {
        [Header("Superellipse / Squircle Settings")]
        [Tooltip("Superellipse exponent n. n = 2 -> ellipse-like; larger n -> squarer. Must be > 0.")]
        public float roundness = 2f; // n

        [Tooltip("How many segments to sample per corner quarter (number of intervals). More -> smoother.")]
        [Range(1, 256)]
        public int segmentsPerCorner = 12;

        [Header("Corner Radii (x = horizontal radius, y = vertical radius)")]
        public float radiusTopLeft = 0f;
        public float radiusTopRight = 0f;
        public float radiusBottomRight = 0f;
        public float radiusBottomLeft = 0f;

        const float kMinRoundness = 0.0001f;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();

            // clamp / validate
            float n = Mathf.Max(roundness, kMinRoundness);
            int seg = Mathf.Max(1, segmentsPerCorner);

            Rect rect = GetPixelAdjustedRect();
            float xMin = rect.xMin;
            float xMax = rect.xMax;
            float yMin = rect.yMin;
            float yMax = rect.yMax;
            float width = rect.width;
            float height = rect.height;

            // copy radii
            Vector2 tl = radiusTopLeft * Vector2.one;
            Vector2 tr = radiusTopRight * Vector2.one;
            Vector2 br = radiusBottomRight * Vector2.one;
            Vector2 bl = radiusBottomLeft * Vector2.one;

            float halfW = width * 0.5f;
            float halfH = height * 0.5f;

            // More robust clamping: ensure sum of opposite radii <= dimension
            float clampX = Mathf.Max(0.0001f, Mathf.Min(halfH, halfW));
            float clampY = Mathf.Max(0.0001f, Mathf.Min(halfH, halfW));

            tl.x = Mathf.Clamp(tl.x, 0.1f, clampX);
            tr.x = Mathf.Clamp(tr.x, 0.1f, clampX);
            br.x = Mathf.Clamp(br.x, 0.1f, clampX);
            bl.x = Mathf.Clamp(bl.x, 0.1f, clampX);

            tl.y = Mathf.Clamp(tl.y, 0.1f, clampY);
            tr.y = Mathf.Clamp(tr.y, 0.1f, clampY);
            br.y = Mathf.Clamp(br.y, 0.1f, clampY);
            bl.y = Mathf.Clamp(bl.y, 0.1f, clampY);

            // ensure adjacent sums don't exceed edges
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

            // corner centers (where the superellipse quarter is offset from)
            Vector2 centerTL = new Vector2(xMin + tl.x, yMax - tl.y);
            Vector2 centerTR = new Vector2(xMax - tr.x, yMax - tr.y);
            Vector2 centerBR = new Vector2(xMax - br.x, yMin + br.y);
            Vector2 centerBL = new Vector2(xMin + bl.x, yMin + bl.y);

            List<Vector2> outer = new List<Vector2>();

            // We'll use a more explicit function below to avoid confusion:
            void SampleQuarter(Vector2 cornerCenter, float a, float b, float tStart, float tEnd, float signX,
                float signY)
            {
                // if both radii are zero — nothing to add
                if (a <= 0f && b <= 0f)
                {
                    // add exact corner point (outer rectangle corner) only if needed: compute rect corner
                    Vector2 cornerPoint = cornerCenter + new Vector2(signX * a, signY * b);
                    outer.Add(cornerPoint);
                    return;
                }

                // sample seg intervals across [tStart..tEnd]
                for (int i = 0; i <= seg; ++i)
                {
                    float u = (float)i / (float)seg;
                    float t = Mathf.Lerp(tStart, tEnd, u); // t in [tStart, tEnd]
                    // compute cos and sin (both non-negative in [0, pi/2]) but if direction reversed, we still use the same pow
                    float c = Mathf.Cos(t);
                    float s = Mathf.Sin(t);

                    // x = a * cos^(2/n)(t)
                    // y = b * sin^(2/n)(t)
                    float pow = Mathf.Clamp(2f / n, 0f, 10f);
                    // because cos/sin >= 0 inside [0,pi/2], pow is safe.
                    float xv = a * Mathf.Pow(c, pow);
                    float yv = b * Mathf.Pow(s, pow);

                    if (float.IsNaN(xv) || float.IsInfinity(xv)) xv = 0f;
                    if (float.IsNaN(yv) || float.IsInfinity(yv)) yv = 0f;

                    Vector2 world = cornerCenter + new Vector2(signX * xv, signY * yv);
                    outer.Add(world);
                }
            }

            // Build outer CCW:
            // We'll go CCW starting from top edge left->right
            // Top edge left straight endpoint:
            outer.Add(new Vector2(xMin + tl.x, yMax));
            // Top edge right straight endpoint:
            outer.Add(new Vector2(xMax - tr.x, yMax));

            // Top-right corner: top -> right
            // For top->right mapping t: pi/2 -> 0
            SampleQuarter(centerTR, tr.x, tr.y, Mathf.PI / 2f, 0f, +1f, +1f);

            // Right edge points
            outer.Add(new Vector2(xMax, yMax - tr.y));
            outer.Add(new Vector2(xMax, yMin + br.y));

            // Bottom-right corner: right -> bottom, t: 0 -> pi/2
            SampleQuarter(centerBR, br.x, br.y, 0f, Mathf.PI / 2f, +1f, -1f);

            // Bottom edge points
            outer.Add(new Vector2(xMax - br.x, yMin));
            outer.Add(new Vector2(xMin + bl.x, yMin));

            // Bottom-left corner: bottom -> left, t: pi/2 -> 0
            SampleQuarter(centerBL, bl.x, bl.y, Mathf.PI / 2f, 0f, -1f, -1f);

            // Left edge points
            outer.Add(new Vector2(xMin, yMin + bl.y));
            outer.Add(new Vector2(xMin, yMax - tl.y));

            // Top-left corner: left -> top, t: 0 -> pi/2
            SampleQuarter(centerTL, tl.x, tl.y, 0f, Mathf.PI / 2f, -1f, +1f);

            // remove consecutive duplicates and final duplicate-first
            for (int i = outer.Count - 1; i > 0; --i)
            {
                if (Vector2.Distance(outer[i], outer[i - 1]) < 1e-6f)
                    outer.RemoveAt(i);
            }

            if (outer.Count > 1 && Vector2.Distance(outer[0], outer[outer.Count - 1]) < 1e-6f)
                outer.RemoveAt(outer.Count - 1);

            // Build mesh: center + outer triangle fan
            Vector2 center = rect.center;
            Color32 col = color;

            vh.AddVert(center, col, new Vector2(0.5f, 0.5f));
            foreach (var p in outer)
            {
                Vector4 uv = new Vector2((p.x - xMin) / width, (p.y - yMin) / height);
                uv.z = Vector2.Distance(uv, Vector2.zero);
                vh.AddVert(p, col, uv);
            }

            int outerCount = outer.Count;
            if (outerCount >= 2)
            {
                for (int i = 0; i < outerCount; ++i)
                {
                    int i0 = 0;
                    int i1 = 1 + i;
                    int i2 = 1 + ((i + 1) % outerCount);
                    vh.AddTriangle(i0, i1, i2);
                }
            }

            BezierContour c = new BezierContour()
            {
                Closed = true,
                Segments = new BezierPathSegment[]
                {
                    new BezierPathSegment(){}
                }
            };
            
            Painter2D painter = new Painter2D();
            
        }
    }
}