// M3 goal 6: record touches on the browser's real clock (Event.timeStamp, the performance.now timeline) so taps don't depend on Unity's frame times.
// Passive listeners only: Unity's own touch input is untouched. C# drains the queue with DW_TouchRead (5 floats per event:
// type 0 start / 1 move / 2 end / 3 cancel / 4 reset, id, ms since init, x, y in canvas pixels with y up like Unity's screen space).
// A reset (forget every finger) is sent before a touchstart that is the only finger on the screen, and on blur / page hidden,
// so a touchend the page never saw (OS gesture, app switch, queue overflow) cannot leave a finger stuck down.
mergeInto(LibraryManager.library, {
  DW_TouchInit: function () {
    if (typeof window === 'undefined' || window.__dwTouchQ) return 1;
    var canvas = (typeof Module !== 'undefined' && Module.canvas) || document.querySelector('canvas');
    if (!canvas) return 0;
    var q = [];
    var t0 = performance.now();
    var touched = false;   // resets on blur / hidden only once this page has seen a touch (desktop stays mouse-only)
    window.__dwTouchQ = q;
    function push(type, e) {
      var r = canvas.getBoundingClientRect();
      var sx = canvas.width / Math.max(1, r.width), sy = canvas.height / Math.max(1, r.height);
      // the event's own input timestamp (same clock as performance.now): a busy main thread delays dispatch, not this
      var stamp = (e.timeStamp && e.timeStamp > 0) ? e.timeStamp : performance.now();
      var now = stamp - t0;
      touched = true;
      if (type === 0 && e.touches && e.touches.length === e.changedTouches.length) q.push(4, 0, now, 0, 0);
      for (var i = 0; i < e.changedTouches.length; i++) {
        var t = e.changedTouches[i];
        q.push(type, t.identifier % 1000000, now, (t.clientX - r.left) * sx, (r.bottom - t.clientY) * sy);
      }
      if (q.length > 5 * 512) q.splice(0, q.length - 5 * 512);
    }
    var o = { passive: true, capture: true };
    canvas.addEventListener('touchstart', function (e) { push(0, e); }, o);
    canvas.addEventListener('touchmove', function (e) { push(1, e); }, o);
    canvas.addEventListener('touchend', function (e) { push(2, e); }, o);
    canvas.addEventListener('touchcancel', function (e) { push(3, e); }, o);
    function reset() { if (!touched) return; q.push(4, 0, performance.now() - t0, 0, 0); if (q.length > 5 * 512) q.splice(0, q.length - 5 * 512); }
    window.addEventListener('blur', function (e) { if (e.target === window) reset(); }, { passive: true });
    document.addEventListener('visibilitychange', function () { if (document.hidden) reset(); }, { passive: true });
    return 1;
  },
  DW_TouchRead: function (ptr, maxEvents) {
    var q = window.__dwTouchQ;
    if (!q || q.length === 0) return 0;
    var n = Math.min(maxEvents, Math.floor(q.length / 5));
    var base = ptr >>> 2;
    for (var i = 0; i < n * 5; i++) HEAPF32[base + i] = q[i];
    q.splice(0, n * 5);
    return n;
  },
  DW_DevicePixelRatio: function () { return (typeof window !== 'undefined' && window.devicePixelRatio) || 1; },
  DW_IsTouchDevice: function () { return (typeof navigator !== 'undefined' && navigator.maxTouchPoints > 0) || (typeof window !== 'undefined' && 'ontouchstart' in window) ? 1 : 0; }
});
