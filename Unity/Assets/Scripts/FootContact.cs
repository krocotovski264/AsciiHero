using System;

namespace AsciiHero
{
    // A short, causal approximation to spacetime retargeting. Solve only for
    // deviations from the authored tracks. Never low-pass the pose itself.
    internal sealed class FootContact
    {
        float anchorX, anchorZ, lastX, lastZ, dx, dz, vx, vz, release, startX, startZ;
        bool planted, spent;
        public float Weight { get; private set; }

        public void Reset()
        {
            planted = spent = false;
            dx = dz = vx = vz = release = Weight = 0;
        }

        // p = previous offset, e = desired offset now, n = predicted next offset.
        // Minimize (x-e)^2 + (y-n)^2 + a[(x-p)^2+(y-x)^2]
        //          + b[(x-p-v*dt)^2+(y-2x+p)^2] for current x and future y.
        // Solve the 2x2 normal equations per axis and apply only the first sample.
        static void Solve(float e, float n, float dt, float limit, ref float p, ref float v)
        {
            float a = .006f / dt; a *= a;
            float b = .009f / dt; b *= b; b *= b;
            float A = 1 + 2*a + 5*b, D = 1 + a + b, cross = a + 2*b;
            float r = e + a*p + b*(3*p + v*dt), s = n - b*p;
            float x = (D*r + cross*s) / (A*D - cross*cross);
            v = Math.Clamp((x-p)/dt,-limit,limit);
            p += v*dt;
        }

        public void Step(float dt, float contact, float clearance, float length,
                         ref float x, ref float z)
        {
            if (dt <= 0 || dt > .15f || length < .01f) { Reset(); return; }
            dt = Math.Max(.004f,dt);
            bool lifted = contact < .38f || clearance > .12f*length;
            if (lifted) spent = false;
            if (!planted && !spent && contact >= .64f && clearance <= .075f*length)
            {
                planted = true;
                anchorX = x + dx; anchorZ = z + dz;
                lastX = x; lastZ = z;
                release = vx = vz = 0;
            }
            float ex = anchorX-x, ez = anchorZ-z;
            float distance2 = ex*ex + ez*ez;
            if (planted && (lifted || distance2 > .04f*length*length))
            {
                // Do not re-grab a sliding foot until the next swing.
                spent = !lifted;
                planted = false;
                release = 1;
                startX = dx; startZ = dz;
            }
            if (planted)
            {
                float bound = length * 1.6f;
                float px = ex + Math.Clamp(x-lastX,-bound*dt,bound*dt);
                float pz = ez + Math.Clamp(z-lastZ,-bound*dt,bound*dt);
                lastX = x; lastZ = z;
                Solve(ex,px,dt,bound,ref dx,ref vx);
                Solve(ez,pz,dt,bound,ref dz,ref vz);
                Weight = 1;
            }
            else if (release > 0)
            {
                release = Math.Max(0,release-dt/.105f);
                Weight = release*release*(3-2*release);
                dx = startX*Weight; dz = startZ*Weight;
            }
            x += dx; z += dz;
        }

        // Vertical component of the reach sphere, in world metres.
        public static float RequiredDrop(float horizontal2, float down, float length)
        {
            float reach = .988f*length;
            return Math.Clamp(down - (float)Math.Sqrt(Math.Max(0,reach*reach-horizontal2)),0,.065f*length);
        }
    }
}
