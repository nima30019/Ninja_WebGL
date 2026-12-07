// Unity WebGL <-> MediaPipe HandLandmarker bridge (handvision/unity-bridge.js, window.HandVisionUnity).
// Matches DroneVision.jslib pattern: raw landmarks come to C#, decision logic runs in C#, UI feedback returns to page.

mergeInto(LibraryManager.library, {

  HandVision_Start: function (jsonPtr) {
    var json = UTF8ToString(jsonPtr);
    if (window.HandVisionUnity) window.HandVisionUnity.start(json);
    else window.__handVisionPending = json;
  },

  HandVision_Read: function (bufPtr, len) {
    var b = window.HandVisionUnity;
    if (!b) return 0;
    var src = b.read();
    var n = Math.min(len, src.length);
    HEAPF32.set(src.subarray(0, n), bufPtr >> 2);
    return n;
  },

  HandVision_SetUi: function (activeIndex, hasHand, hasWrongHand, isFist, fistScore, normX, normY, showReticle) {
    if (window.HandVisionUnity) {
      window.HandVisionUnity.setUi(activeIndex, !!hasHand, !!hasWrongHand, !!isFist, fistScore, normX, normY, !!showReticle);
    }
  },

  HandVision_SetPaused: function (paused) {
    if (window.HandVisionUnity) window.HandVisionUnity.setPaused(!!paused);
  },

  HandVision_Stop: function () {
    if (window.HandVisionUnity) window.HandVisionUnity.stop();
  },

  HandVision_Retry: function () {
    if (window.HandVisionUnity) window.HandVisionUnity.retry();
  },
});
