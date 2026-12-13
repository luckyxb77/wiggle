using System;
using System.Drawing;

sealed class Gesture {
    sealed class Axis {
        double origin, peak;
        long start;
        int direction, legs;
        public void Reset(double x, long now) {
            origin = peak = x;
            start = now;
            direction = legs = 0;
        }
        public bool Feed(double x, long now, int threshold) {
            if (now - start > 460) Reset(x, now);
            if (direction == 0) {
                if (Math.Abs(x - origin) < threshold) return false;
                direction = Math.Sign(x - origin);
                peak = x;
                legs = 1;
                return false;
            }
            double delta = (x - peak) * direction;
            if (delta > 0) peak = x;
            if (delta > -threshold) return false;
            peak = x;
            direction = -direction;
            return ++legs >= 4;
        }
    }
    readonly Axis horizontal = new Axis(), vertical = new Axis();
    Point previous;
    long lastMove;
    bool ready;
    public bool Feed(Point p, long t, bool pressed, int threshold) {
        if (!ready || pressed || t - lastMove > 115 ||
            Math.Abs(p.X - previous.X) > 420 || Math.Abs(p.Y - previous.Y) > 420) {
            horizontal.Reset(p.X, t);
            vertical.Reset(p.Y, t);
            previous = p;
            lastMove = t;
            ready = true;
            return false;
        }
        if (p == previous) return false;
        previous = p;
        lastMove = t;
        bool x = horizontal.Feed(p.X, t, threshold);
        bool y = vertical.Feed(p.Y, t, threshold);
        if (x || y) {
            horizontal.Reset(p.X, t);
            vertical.Reset(p.Y, t);
        }
        return x || y;
    }
}
