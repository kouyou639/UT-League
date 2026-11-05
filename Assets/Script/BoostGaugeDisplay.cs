using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// BoostGauge.fbx(Blender製)の表示担当。
/// 子オブジェクト Seg0, Seg1, ... Seg25 を、残量に応じて右端から左へ連続的に縮める。
/// 境目の1個は消さずに細くしていくので、目盛りの間もなめらかに減る。
/// 残量の計算は VRPlayerController 側で行い、SetRatio(0〜1) を呼ぶだけ。
/// </summary>
public class BoostGaugeDisplay : MonoBehaviour
{
    [Tooltip("ゲージの1目盛りオブジェクトの名前の接頭辞(Seg0, Seg1... の Seg)")]
    [SerializeField] private string segmentPrefix = "Seg";

    [Tooltip("縮む向きが逆(左から右へ縮む)になっていたらチェックを入れる")]
    [SerializeField] private bool invertDirection = false;

    private class Segment
    {
        public GameObject go;
        public Transform tr;
        public Vector3 basePos;
        public Vector3 baseScale;
        public float anchorX; // 縮むときに固定する端(メッシュ内のx座標)
    }

    private readonly List<Segment> segments = new List<Segment>();
    private bool collected;
    private float lastRatio = -1f;

    private void Awake()
    {
        Collect();
        SetRatio(1f);
    }

    private void Collect()
    {
        if (collected) return;
        collected = true;

        var found = new List<KeyValuePair<int, Transform>>();
        var regex = new Regex("^" + Regex.Escape(segmentPrefix) + @"(\d+)");
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            Match m = regex.Match(t.name);
            if (m.Success) found.Add(new KeyValuePair<int, Transform>(int.Parse(m.Groups[1].Value), t));
        }
        // 通常は番号の小さい方が左端。invertDirection のときは逆順にする
        found.Sort((a, b) => invertDirection ? b.Key.CompareTo(a.Key) : a.Key.CompareTo(b.Key));

        foreach (var kv in found)
        {
            var seg = new Segment { go = kv.Value.gameObject, tr = kv.Value };
            seg.basePos = seg.tr.localPosition;
            seg.baseScale = seg.tr.localScale;

            var mf = seg.tr.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                var b = mf.sharedMesh.bounds;
                seg.anchorX = invertDirection ? b.max.x : b.min.x;
            }
            segments.Add(seg);
        }

        if (segments.Count == 0)
            Debug.LogWarning($"[BoostGaugeDisplay] '{segmentPrefix}数字' という名前の子オブジェクトが見つかりません。", this);
    }

    /// <summary>ratio: 0(空)〜1(満タン)</summary>
    public void SetRatio(float ratio)
    {
        Collect();
        int count = segments.Count;
        if (count == 0) return;

        ratio = Mathf.Clamp01(ratio);
        if (Mathf.Approximately(ratio, lastRatio)) return;
        lastRatio = ratio;

        float filled = ratio * count; // 例: 12.4 → 12個は満タン、13個目は40%の幅
        for (int i = 0; i < count; i++)
        {
            var s = segments[i];
            float f = Mathf.Clamp01(filled - i); // この目盛りの残り具合(0〜1)

            if (f <= 0f)
            {
                s.go.SetActive(false);
                continue;
            }

            s.go.SetActive(true);
            if (f >= 1f)
            {
                s.tr.localPosition = s.basePos;
                s.tr.localScale = s.baseScale;
            }
            else
            {
                // 端(anchorX)を固定したまま幅だけ縮める
                Vector3 scale = s.baseScale;
                scale.x *= f;
                s.tr.localScale = scale;
                s.tr.localPosition = s.basePos + s.tr.localRotation * new Vector3((1f - f) * s.baseScale.x * s.anchorX, 0f, 0f);
            }
        }
    }
}