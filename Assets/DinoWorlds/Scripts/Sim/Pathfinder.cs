using System.Collections.Generic;

namespace DinoWorlds.Sim
{
    /// <summary>
    /// Deterministic 8-way Dijkstra on the tile grid. Fixed neighbour order, ties broken by tile index,
    /// so a given board state always yields the same path.
    /// </summary>
    public sealed class Pathfinder
    {
        static readonly int[] DX = { 0, 1, 0, -1, 1, 1, -1, -1 };
        static readonly int[] DY = { 1, 0, -1, 0, 1, -1, -1, 1 };

        readonly int _w, _h;
        readonly int[] _cost;
        readonly int[] _prev;
        readonly int[] _stamp;
        int _gen;
        readonly List<long> _heap = new List<long>();

        public Pathfinder(int w, int h)
        {
            _w = w; _h = h;
            _cost = new int[w * h]; _prev = new int[w * h]; _stamp = new int[w * h];
        }

        /// <param name="blocked">tile can never be entered</param>
        /// <param name="penalty">extra cost to enter (hedges)</param>
        /// <param name="goal">tile is a valid destination</param>
        public bool Find(int start, System.Func<int, bool> blocked, System.Func<int, int> penalty, System.Func<int, bool> goal, List<int> outPath)
        {
            outPath.Clear();
            _gen++;
            _heap.Clear();
            Set(start, 0, -1);
            Push(0, start);
            while (_heap.Count > 0)
            {
                long top = Pop();
                int c = (int)(top >> 20), i = (int)(top & 0xFFFFF);
                if (c > _cost[i]) continue;
                if (goal(i))
                {
                    for (int p = i; p != start && p >= 0; p = _prev[p]) outPath.Add(p);
                    outPath.Reverse();
                    return true;
                }
                int x = i % _w, y = i / _w;
                for (int d = 0; d < 8; d++)
                {
                    int nx = x + DX[d], ny = y + DY[d];
                    if (nx < 0 || ny < 0 || nx >= _w || ny >= _h) continue;
                    int n = ny * _w + nx;
                    if (blocked(n)) continue;
                    int step = 10;
                    if (d >= 4)
                    {
                        // no corner cutting past blockers or hedges
                        int a = y * _w + nx, b = ny * _w + x;
                        if (blocked(a) || blocked(b) || penalty(a) > 0 || penalty(b) > 0) continue;
                        step = 14;
                    }
                    int nc = c + step + penalty(n);
                    if (_stamp[n] != _gen || nc < _cost[n]) { Set(n, nc, i); Push(nc, n); }
                }
            }
            return false;
        }

        void Set(int i, int c, int prev) { _stamp[i] = _gen; _cost[i] = c; _prev[i] = prev; }

        void Push(int cost, int idx)
        {
            long v = ((long)cost << 20) | (long)idx; // cost-major, tile-index tie-break
            _heap.Add(v);
            int k = _heap.Count - 1;
            while (k > 0)
            {
                int p = (k - 1) >> 1;
                if (_heap[p] <= v) break;
                _heap[k] = _heap[p]; k = p;
            }
            _heap[k] = v;
        }

        long Pop()
        {
            long top = _heap[0];
            long last = _heap[_heap.Count - 1];
            _heap.RemoveAt(_heap.Count - 1);
            int n = _heap.Count;
            if (n > 0)
            {
                int k = 0;
                while (true)
                {
                    int l = 2 * k + 1;
                    if (l >= n) break;
                    int r = l + 1;
                    int m = (r < n && _heap[r] < _heap[l]) ? r : l;
                    if (_heap[m] >= last) break;
                    _heap[k] = _heap[m]; k = m;
                }
                _heap[k] = last;
            }
            return top;
        }
    }
}
