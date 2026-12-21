// hypotf for the tracker, correctly rounded, as Apple's libm gives it on iOS (the same function as
// bktrack/bindings/android/bkt_hypotf.cpp).
//
// bktrack calls std::hypot on floats (sizes, distances, thresholds). A libm that rounds hypotf differently in the last
// place sends a threshold that a box size sits right on the other way, and a session then replays differently than on
// iOS. Apple's hypotf equals the correctly rounded result below on every input tested, so with it Windows computes what
// iOS and Android compute. Linked into bktrack.dll only (it exports just the bkt_* functions, bktrack.def): the
// tracker's own calls use it, nothing else in the app.
extern "C" float hypotf(float x, float y) {
    if (__builtin_isinf(x) || __builtin_isinf(y)) return __builtin_inff();
    // x * x and y * y are exact in double; the sum and the square root are rounded once each, the result is the
    // correctly rounded float hypotenuse (except an exact tie after the double rounding, which no float input reaches)
    const double xd = (double)x, yd = (double)y;
    return (float)__builtin_sqrt(xd * xd + yd * yd);
}
