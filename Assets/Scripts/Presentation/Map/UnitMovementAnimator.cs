using System.Collections.Generic;
using Core.Combat;
using Core.Simulation;
using UnityEngine;

namespace Presentation.Map
{
    /// <summary>
    /// Animates moving units along the curved road paths at a constant world-space velocity,
    /// so longer roads and multi-hop caravans naturally take proportionally longer.
    /// </summary>
    public sealed class UnitMovementAnimator : MonoBehaviour
    {
        [SerializeField] private float _moveSpeed = 14f;
        [SerializeField] private float _bobAmplitude = 0.06f;
        [SerializeField] private float _bobFrequency = 2.0f;
        [SerializeField] private float _tokenWorldScale = 0.65f;

        private sealed class ActiveMove
        {
            public GameObject Go;
            public Vector2[] Points;
            public float[] CumulativeDistances;
            public float TotalLength;
            public float DistanceTraveled;
        }

        private GameSession _session;
        private MapEdgeRenderer _edgeRenderer;
        private readonly List<ActiveMove> _activeMoves = new();
        private readonly Dictionary<(UnitType, int), Sprite> _spriteCache = new();
        private readonly List<Vector2> _pathScratch = new();

        public void Initialize(GameSession session, MapEdgeRenderer edgeRenderer)
        {
            if (_session != null)
            {
                _session.UnitsMoved -= OnUnitsMoved;
            }

            _session = session;
            _edgeRenderer = edgeRenderer;

            if (_session != null)
            {
                _session.UnitsMoved += OnUnitsMoved;
            }
        }

        private void OnUnitsMoved(UnitMovementReport report)
        {
            if (report == null || report.Path == null || report.Path.Count < 2 || _edgeRenderer == null)
            {
                return;
            }

            _pathScratch.Clear();
            for (int i = 0; i < report.Path.Count - 1; i++)
            {
                int fromId = report.Path[i];
                int toId = report.Path[i + 1];

                int prevCount = _pathScratch.Count;
                if (_edgeRenderer.TryGetRoadPoints(fromId, toId, _pathScratch))
                {
                    // Avoid duplicate junction vertex between consecutive caravan hops
                    if (prevCount > 0 && _pathScratch.Count > prevCount)
                    {
                        _pathScratch.RemoveAt(prevCount);
                    }
                }
            }

            if (_pathScratch.Count < 2) return;

            var points = _pathScratch.ToArray();
            var cumDist = new float[points.Length];
            float totalLen = 0f;
            cumDist[0] = 0f;
            for (int i = 1; i < points.Length; i++)
            {
                totalLen += Vector2.Distance(points[i - 1], points[i]);
                cumDist[i] = totalLen;
            }

            if (totalLen < 0.05f) return;

            var go = new GameObject($"MovingUnit_{report.PlayerId}_{report.PrimaryUnitType}");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(points[0].x, points[0].y, -0.05f);
            go.transform.localScale = Vector3.one * _tokenWorldScale;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = GetOrBakeSprite(report.PrimaryUnitType, report.PlayerId);
            sr.sortingOrder = 7;

            _activeMoves.Add(new ActiveMove
            {
                Go = go,
                Points = points,
                CumulativeDistances = cumDist,
                TotalLength = totalLen,
                DistanceTraveled = 0f
            });
        }

        private void Update()
        {
            if (_activeMoves.Count == 0) return;

            float step = Mathf.Max(0.1f, _moveSpeed) * Time.deltaTime;
            for (int i = _activeMoves.Count - 1; i >= 0; i--)
            {
                var move = _activeMoves[i];
                move.DistanceTraveled += step;

                if (move.DistanceTraveled >= move.TotalLength)
                {
                    if (move.Go != null) Destroy(move.Go);
                    _activeMoves.RemoveAt(i);
                    continue;
                }

                Vector2 pos = EvaluatePolylineAtDistance(move.Points, move.CumulativeDistances, move.DistanceTraveled);
                float bob = (0.5f - 0.5f * Mathf.Cos(move.DistanceTraveled * _bobFrequency)) * _bobAmplitude;
                move.Go.transform.position = new Vector3(pos.x, pos.y + bob, -0.05f);
            }
        }

        private static Vector2 EvaluatePolylineAtDistance(Vector2[] points, float[] cumDist, float dist)
        {
            int last = points.Length - 1;
            if (dist <= 0f) return points[0];
            if (dist >= cumDist[last]) return points[last];

            // Binary search for the segment containing dist
            int lo = 0;
            int hi = last;
            while (lo + 1 < hi)
            {
                int mid = (lo + hi) >> 1;
                if (cumDist[mid] <= dist) lo = mid;
                else hi = mid;
            }

            float segStart = cumDist[lo];
            float segLen = cumDist[hi] - segStart;
            float t = segLen > 1e-5f ? (dist - segStart) / segLen : 0f;
            return Vector2.Lerp(points[lo], points[hi], t);
        }

        private Sprite GetOrBakeSprite(UnitType unitType, int playerId)
        {
            var key = (unitType, playerId);
            if (_spriteCache.TryGetValue(key, out var cached) && cached != null)
            {
                return cached;
            }

            var sprite = UnitSpriteBaker.Bake(unitType, PlayerPalette.ForPlayerId(playerId));
            _spriteCache[key] = sprite;
            return sprite;
        }

        private void OnDestroy()
        {
            if (_session != null)
            {
                _session.UnitsMoved -= OnUnitsMoved;
            }

            for (int i = 0; i < _activeMoves.Count; i++)
            {
                if (_activeMoves[i].Go != null) Destroy(_activeMoves[i].Go);
            }

            _activeMoves.Clear();

            foreach (var sprite in _spriteCache.Values)
            {
                if (sprite == null) continue;
                if (sprite.texture != null) Destroy(sprite.texture);
                Destroy(sprite);
            }

            _spriteCache.Clear();
        }
    }
}
