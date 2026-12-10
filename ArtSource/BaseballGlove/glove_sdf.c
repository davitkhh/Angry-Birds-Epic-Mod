/* glove_sdf.c — cel-shaded SDF raymarcher for MainHand_BaseballGlove (Bomb / bird_black).
 *
 * The glove is modelled in its own frame (x = palm normal / "forward", y = fingers, z = thumb side)
 * and placed in GAME space (the bird's idle pose on screen: X right, Y up, Z toward the camera):
 *   - palm faces the way Bomb looks (+X), turned PALM_DOWN deg downward,
 *   - and turned TOWARD_CAM deg toward the camera (matches the cuff ellipse of MainHand_Black_Set_04).
 * The sprite is then rendered counter-rotated by BONE_IDLE deg, the MainHand bone's Idle rotation,
 * so on the rig it shows the glove exactly as posed above.
 *
 * usage: glove_sdf <clench 0..1> <out prefix> [W H SS]
 * writes <prefix>_fill.rgba, <prefix>_ink.rgba, <prefix>_lace.a (raw, W*SS x H*SS, top row first)
 */
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define PALM_DOWN 25.0
#define TOWARD_CAM 22.0
#define BONE_IDLE 40.0
#define MODEL_SCALE 1.8   /* model px -> sprite px: the pocket holds one Blue bird (Body 86x102) */

typedef struct { double x, y, z; } V;
static V v(double x, double y, double z) { V r = {x, y, z}; return r; }
static V add(V a, V b) { return v(a.x + b.x, a.y + b.y, a.z + b.z); }
static V sub(V a, V b) { return v(a.x - b.x, a.y - b.y, a.z - b.z); }
static V mul(V a, double s) { return v(a.x * s, a.y * s, a.z * s); }
static double dot(V a, V b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
static V cross(V a, V b) { return v(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x); }
static double len(V a) { return sqrt(dot(a, a)); }
static V nrm(V a) { double l = len(a); return l > 0 ? mul(a, 1.0 / l) : a; }
static double rad(double d) { return d * M_PI / 180.0; }
static double mixd(double a, double b, double t) { return a + (b - a) * t; }

/* ------------------------------------------------------------------ primitives */
enum { CAP, ELL };
enum { LEATHER, LACE, STITCH };
typedef struct {
    int type, part, mat, smooth;  /* smooth: joins the leather body with a smooth union */
    V a, b; double ra, rb;        /* capsule (rounded cone approx) */
    V f; double flat;             /* squash along f (fraction of radius) */
    V c, r;                       /* ellipsoid */
} Prim;
static Prim P[1600];
static int NP = 0;

static void cluster(void);
static int DIRTY = 1;
static void cap(V a, V b, double ra, double rb, V f, double flat, int part, int mat, int smooth) {
    DIRTY = 1;
    Prim *p = &P[NP++];
    memset(p, 0, sizeof *p);
    p->type = CAP; p->a = a; p->b = b; p->ra = ra; p->rb = rb; p->f = nrm(f); p->flat = flat;
    p->part = part; p->mat = mat; p->smooth = smooth;
}
static void ell(V c, V r, int part) {
    DIRTY = 1;
    Prim *p = &P[NP++];
    memset(p, 0, sizeof *p);
    p->type = ELL; p->c = c; p->r = r; p->part = part; p->mat = LEATHER; p->smooth = 1;
}

static double prim_d(const Prim *p, V q) {
    if (p->type == ELL) {
        V s = v((q.x - p->c.x) / p->r.x, (q.y - p->c.y) / p->r.y, (q.z - p->c.z) / p->r.z);
        V s2 = v(s.x / p->r.x, s.y / p->r.y, s.z / p->r.z);
        double k0 = len(s), k1 = len(s2);
        if (k1 < 1e-9) return -fmin(p->r.x, fmin(p->r.y, p->r.z));
        return k0 * (k0 - 1.0) / k1;
    }
    V ab = sub(p->b, p->a), aq = sub(q, p->a);
    double h = dot(aq, ab) / dot(ab, ab);
    h = h < 0 ? 0 : (h > 1 ? 1 : h);
    V d = sub(aq, mul(ab, h));
    double along = dot(d, p->f);
    V perp = sub(d, mul(p->f, along));
    double r = mixd(p->ra, p->rb, h);
    along /= p->flat;
    return sqrt(dot(perp, perp) + along * along) - r;
}

#define KSMOOTH 4.0
/* the pocket: a sphere carved out of the leather body (smooth subtraction); fingers/thumb wrap round it */
static V POCKET_C; static double POCKET_R = 0;
static double carve(V q, double body) {
    if (POCKET_R <= 0) return body;
    double ds = -(len(sub(q, POCKET_C)) - POCKET_R), k = 3.0;
    double h = fmax(k - fabs(body - ds), 0.0) / k;
    return fmax(body, ds) + h * h * k * 0.25;
}
/* hard (non-blended) prims are grouped into runs of consecutive prims with a bounding sphere each
   (they are built along paths, so consecutive ones sit together); scene() skips a run whose sphere
   is farther than the nearest surface found so far. Built by cluster() after build(). */
#define CL 10
static int NSMOOTH = 0, SM[64], NCL = 0, CLS[400], CLN[400];
static V CLC[400]; static double CLR[400];
static int HARDI[1600];
static void cluster(void) {
    int nh = 0; NSMOOTH = 0; NCL = 0;
    for (int i = 0; i < NP; i++) { if (P[i].smooth) SM[NSMOOTH++] = i; else HARDI[nh++] = i; }
    for (int s0 = 0; s0 < nh; s0 += CL) {
        int n = nh - s0 < CL ? nh - s0 : CL;
        V c = v(0, 0, 0);
        for (int k = 0; k < n; k++) { Prim *p = &P[HARDI[s0 + k]]; c = add(c, mul(add(p->a, p->b), 0.5 / n)); }
        double r = 0;
        for (int k = 0; k < n; k++) {
            Prim *p = &P[HARDI[s0 + k]];
            r = fmax(r, len(sub(p->a, c)) + p->ra);
            r = fmax(r, len(sub(p->b, c)) + p->rb);
        }
        CLS[NCL] = s0; CLN[NCL] = n; CLC[NCL] = c; CLR[NCL] = r; NCL++;
    }
}
static double scene(V q, int *part, int *mat) {
    if (DIRTY) { cluster(); DIRTY = 0; }
    double body = 1e9, hard = 1e9;
    int bp = 0, hp = 0, hm = 0;
    double best = 1e9;
    for (int k = 0; k < NSMOOTH; k++) {
        int i = SM[k];
        double d = prim_d(&P[i], q);
        if (d < best) { best = d; bp = P[i].part; }
        double hh = fmax(KSMOOTH - fabs(body - d), 0.0) / KSMOOTH;
        body = fmin(body, d) - hh * hh * KSMOOTH * 0.25;
    }
    for (int c = 0; c < NCL; c++) {
        double ds = len(sub(q, CLC[c])) - CLR[c];
        if (ds > fmin(hard, body)) continue;
        for (int k = 0; k < CLN[c]; k++) {
            int i = HARDI[CLS[c] + k];
            double d = prim_d(&P[i], q);
            if (d < hard) { hard = d; hp = P[i].part; hm = P[i].mat; }
        }
    }
    body = carve(q, body);
    if (hard < body) { if (part) *part = hp; if (mat) *mat = hm; return hard; }
    if (part) *part = bp;
    if (mat) *mat = LEATHER;
    return body;
}

/* ------------------------------------------------------------------ glove build */
typedef struct { V p[4]; V d[4]; V f[4]; double r[4]; } Chain;

static Chain chain(V base, V dir, V fwd, const double *seg, const double *bend, double r0, double r1,
                   int part, double flat) {
    Chain c;
    dir = nrm(dir);
    fwd = nrm(sub(fwd, mul(dir, dot(fwd, dir))));
    V p = base;
    double total = seg[0] + seg[1] + seg[2], acc = 0;
    for (int k = 0; k < 3; k++) {
        double a = rad(bend[k]);
        V nd = add(mul(dir, cos(a)), mul(fwd, sin(a)));
        V nf = sub(mul(fwd, cos(a)), mul(dir, sin(a)));
        dir = nd; fwd = nf;
        V q = add(p, mul(dir, seg[k]));
        double ra = mixd(r0, r1, acc / total), rb = mixd(r0, r1, (acc + seg[k]) / total);
        cap(p, q, ra, rb, fwd, flat, part, LEATHER, 1);
        c.p[k] = p; c.d[k] = dir; c.f[k] = fwd; c.r[k] = ra;
        p = q; acc += seg[k];
    }
    c.p[3] = p; c.d[3] = dir; c.f[3] = fwd; c.r[3] = r1;
    return c;
}

/* a 3-segment stall that wraps round the pocket: each segment bends (toward the pocket centre) just enough
   that its end lies on the shell |q - C| = shell; frames/flatten face the pocket. */
static Chain wrap_chain(V base, V dir, const double *seg, V C, double shell, double r0, double r1, int part, double flat) {
    Chain c;
    V p = base;
    dir = nrm(dir);
    double total = seg[0] + seg[1] + seg[2], acc = 0;
    for (int k = 0; k < 3; k++) {
        V to = sub(C, p);
        V f = sub(to, mul(dir, dot(to, dir)));
        f = len(f) > 1e-6 ? nrm(f) : v(1, 0, 0);
        /* bisection on the bend angle: distance to C of the segment end vs the shell */
        double lo = rad(-25), hi = rad(120), a = 0;
        for (int it = 0; it < 50; it++) {
            a = 0.5 * (lo + hi);
            V nd = add(mul(dir, cos(a)), mul(f, sin(a)));
            double dist = len(sub(add(p, mul(nd, seg[k])), C));
            if (dist > shell) lo = a; else hi = a;
        }
        /* bend half before the segment so the capsule sits on the arc, not on its chord */
        V nd = add(mul(dir, cos(a)), mul(f, sin(a)));
        V q = add(p, mul(nd, seg[k]));
        V mid = mul(add(p, q), 0.5);
        V tf = sub(C, mid); tf = nrm(sub(tf, mul(nd, dot(tf, nd))));
        double ra = mixd(r0, r1, acc / total), rb = mixd(r0, r1, (acc + seg[k]) / total);
        cap(p, q, ra, rb, tf, flat, part, LEATHER, 1);
        c.p[k] = p; c.d[k] = nd; c.f[k] = tf; c.r[k] = ra;
        /* continue along the arc's tangent at q */
        V rq = nrm(sub(q, C));
        V tdir = sub(nd, mul(rq, dot(nd, rq)));
        dir = len(tdir) > 1e-6 ? nrm(tdir) : nd;
        p = q; acc += seg[k];
    }
    c.p[3] = p; c.d[3] = dir; c.f[3] = c.f[2]; c.r[3] = r1;
    return c;
}

/* point at fraction t (0..1) of a chain's length, with its frame */
V chain_at_ext(const void *c, double t, V *d, V *f, double *r);
static V chain_at(const Chain *c, double t, V *d, V *f, double *r) {
    double L[3], tot = 0;
    for (int k = 0; k < 3; k++) { L[k] = len(sub(c->p[k + 1], c->p[k])); tot += L[k]; }
    double s = t * tot;
    for (int k = 0; k < 3; k++) {
        if (s <= L[k] || k == 2) {
            double h = L[k] > 0 ? s / L[k] : 0;
            if (d) *d = c->d[k];
            if (f) *f = c->f[k];
            if (r) *r = mixd(c->r[k], c->r[k + 1], h);
            return add(c->p[k], mul(sub(c->p[k + 1], c->p[k]), h));
        }
        s -= L[k];
    }
    return c->p[3];
}
V chain_at_ext(const void *c, double t, V *d, V *f, double *r) { return chain_at((const Chain *)c, t, d, f, r); }

#define LACE_R 2.1
/* (a lace longer than LACE_MAX is a projection that landed on the wrong surface once the stalls wrap: skipped) */
#define LACE_MAX 17.0
static void lace(V a, V b, int part) {
    if (len(sub(b, a)) > LACE_MAX) return;
    cap(a, b, LACE_R, LACE_R, v(1, 0, 0), 1.0, part, LACE, 0);
}
#define STITCH_R 0.62
static void thread(V a, V b) { cap(a, b, STITCH_R, STITCH_R, v(1, 0, 0), 1.0, 30, STITCH, 0); }

static V GN, GU, GT;      /* glove axes in game space */
static V to_local_dir(V g) { return v(dot(g, GN), dot(g, GU), dot(g, GT)); }

static V normal_at(V p);
/* march from outside (along out) back to the leather surface; only the first n prims count */
static int SURF_N = 0;
static double scene_n(V q) {
    double body = 1e9;
    for (int i = 0; i < SURF_N; i++) {
        double d = prim_d(&P[i], q);
        if (P[i].smooth) { double hh = fmax(KSMOOTH - fabs(body - d), 0.0) / KSMOOTH; body = fmin(body, d) - hh * hh * KSMOOTH * 0.25; }
        else body = fmin(body, d);
    }
    return carve(q, body);
}
static V surf(V inside, V out, int n) {
    SURF_N = n;
    out = nrm(out);
    V p = add(inside, mul(out, 40));
    for (int s = 0; s < 200; s++) {
        double d = scene_n(p);
        if (fabs(d) < 0.01) break;
        p = sub(p, mul(out, d * 0.8));
    }
    return p;
}

/* a dashed run of thread (or lace) along surface points pts[0..n) (each projected onto the leather beforehand) */
static void dashed(V *pts, int n, double dash, double gap, int is_lace, double lift) {
    double acc = 0; int on = 1; V start = pts[0];
    for (int k = 1; k < n; k++) {
        V a = pts[k - 1], b = pts[k];
        double L = len(sub(b, a)), u = 0;
        while (L - u > 1e-6) {
            double left = (on ? dash : gap) - acc, step = fmin(left, L - u);
            V q = add(a, mul(sub(b, a), (u + step) / L));
            if (on && step > 0) { /* extend the current dash */ }
            u += step; acc += step;
            if (acc >= (on ? dash : gap) - 1e-9) {
                if (on) {
                    V na = nrm(normal_at(start)), nb = nrm(normal_at(q));
                    V A = add(start, mul(na, lift)), B = add(q, mul(nb, lift));
                    if (is_lace) lace(A, B, 22); else thread(A, B);
                }
                on = !on; acc = 0; start = q;
            }
        }
    }
}
/* projected points along a chain's side: out = side*sgn*cs + f*cf */
static int chain_row(const void *chp, double t0, double t1, double sgn, double cs, double cf, V *out, int leather_n) {
    const struct { V p[4]; V d[4]; V f[4]; double r[4]; } *c = chp;
    int n = 0;
    for (double t = t0; t <= t1 + 1e-9; t += 0.02) {
        V d, f; double r;
        extern V chain_at_ext(const void *c, double t, V *d, V *f, double *r);
        V A = chain_at_ext(c, t, &d, &f, &r);
        V sd = nrm(cross(d, f));
        out[n++] = surf(A, add(mul(sd, sgn * cs), mul(f, cf)), leather_n);
    }
    return n;
}

static Chain fingers[4], thumb;

/* pocket radius (model units): open = a Blue bird (Body 86 px wide / MODEL_SCALE, plus room);
   clenched = the glove shut round a smaller, still round hollow */
#define POCKET_OPEN 25.0
#define POCKET_SHUT 15.0
static void build(double c) {
    NP = 0;
    POCKET_R = mixd(POCKET_OPEN, POCKET_SHUT, c);
    {
        double fshell = POCKET_R + 13.9 * 0.62 + 0.8;          /* middle finger's shell */
        POCKET_C = v(-3 + fshell * 0.92, mixd(58, 54, c), -3);
    }
    /* palm / heel */
    ell(v(-7 + 2 * c, 30, -4), v(17 + 2 * c, 33, 37 - 4 * c), 0);
    ell(v(-4 + 2 * c, 13, 6), v(16, 15, 28), 0);   /* heel pad bulge, thumb side */

    /* four fingers: index (thumb side) .. pinky */
    const double fz[4] = {16, 2, -12, -25};
    const double fy[4] = {54, 57, 55, 50};
    const double fl[4] = {54, 59, 55, 46};
    const double fr[4] = {13.6, 13.9, 13.3, 12.0};
    const double splay[4] = {5, 0, -5, -10};
    for (int i = 0; i < 4; i++) {
        double z = fz[i] * (1 - 0.12 * c) + 3 * c;
        double x = -3 + (i >= 2 ? 4 * c : 2 * c);
        double sp = rad(splay[i] * (1 - 0.5 * c));
        V dir = v(0, cos(sp), sin(sp));
        double seg[3] = {fl[i] * 0.42, fl[i] * 0.33, fl[i] * 0.25};
        /* stall centre-line shell: the pocket plus the stall's (flattened) half thickness */
        double shell = POCKET_R + fr[i] * 0.62 + 0.8 - (i == 3 ? 1.5 : 0);
        fingers[i] = wrap_chain(v(x, fy[i], z), dir, seg, POCKET_C, shell, fr[i], fr[i] * 0.86, 1 + i, 0.62);
    }
    /* thumb (camera side): comes up from the heel and wraps the pocket from below / the front */
    {
        double seg[3] = {26, 23, 18};
        V dir = nrm(v(0.5, 0.8, 0.12));
        thumb = wrap_chain(v(6 + 2 * c, 14, 20 - 3 * c), dir, seg, POCKET_C, POCKET_R + 15.0 * 0.78 + 0.8, 15.0, 11.5, 5, 0.78);
    }
    /* H-web: three slats from thumb to index, hard-unioned leather */
    for (int k = 0; k < 3; k++) {
        double tt = 0.50 + 0.2 * k, ti = 0.30 + 0.24 * k;
        V a = chain_at(&thumb, tt, NULL, NULL, NULL);
        V b = chain_at(&fingers[0], ti, NULL, NULL, NULL);
        V w = nrm(cross(sub(b, a), v(0, 1, 0)));
        if (w.x < 0) w = mul(w, -1);
        cap(a, b, 4.4, 4.4, w, 0.5, 6 + k, LEATHER, 0);
    }
    /* post joining the slats (the "H" upright), on the web's middle */
    {
        V a = mul(add(chain_at(&thumb, 0.50, 0, 0, 0), chain_at(&fingers[0], 0.30, 0, 0, 0)), 0.5);
        V b = mul(add(chain_at(&thumb, 0.90, 0, 0, 0), chain_at(&fingers[0], 0.78, 0, 0, 0)), 0.5);
        cap(a, b, 3.6, 3.6, v(1, 0, 0), 0.55, 9, LEATHER, 0);
    }

    /* ---------------- laces (all leather is built above; stitches are projected onto it) */
    int leather_n = NP;
    V cam = to_local_dir(v(0, 0, 1));                 /* toward the camera, glove frame */
    /* finger tip loops, and the run of lace linking the tips */
    V tips[5];
    for (int i = 0; i < 4; i++) {
        V d, f; double r;
        V T = chain_at(&fingers[i], 0.9, &d, &f, &r);
        V top = surf(T, d, leather_n), fr = surf(add(T, mul(d, r * 0.25)), f, leather_n), bk = surf(add(T, mul(d, r * 0.25)), mul(f, -1), leather_n);
        lace(fr, top, 10 + i);
        lace(top, bk, 10 + i);
        tips[i] = surf(add(T, mul(d, r * 0.2)), nrm(add(d, mul(f, 0.5))), leather_n);
    }
    for (int i = 0; i < 3; i++) lace(tips[i], tips[i + 1], 14);
    /* thumb tip loop + binding from the thumb tip to the index tip */
    {
        V d, f; double r;
        V T = chain_at(&thumb, 0.9, &d, &f, &r);
        V s = nrm(cross(d, f));
        V top = surf(T, d, leather_n);
        lace(surf(T, s, leather_n), top, 15);
        lace(top, surf(T, mul(s, -1), leather_n), 15);
        for (int k = 0; k < 3; k++) {          /* wraps round each web slat */
            double tt = 0.50 + 0.2 * k, ti = 0.30 + 0.24 * k;
            V A = chain_at(&thumb, tt, NULL, NULL, NULL), B = chain_at(&fingers[0], ti, NULL, NULL, NULL);
            for (int j = 1; j <= 1; j++) {
                V M = add(A, mul(sub(B, A), 0.5));
                V up = v(0, 1, 0), o = dot(cam, v(1, 0, 0)) > 0 ? v(1, 0, 0) : v(-1, 0, 0);
                (void)o;
                lace(add(M, add(mul(cam, 3.4), mul(up, 4.2))), add(M, add(mul(cam, 3.4), mul(up, -4.2))), 16);
            }
        }
    }
    /* edge lacing up the camera-facing side: heel edge then along the outer finger */
    {
        V pts[40], outs[40]; int n = 0;
        int edge = cam.z < 0 ? 3 : -1;              /* pinky (mirrored) or thumb */
        double zs = cam.z < 0 ? -1 : 1;
        for (double y = 14; y <= 48; y += 11) {       /* heel side */
            pts[n] = v(-6, y, -4 + zs * 20); outs[n] = nrm(v(0.15, 0, zs)); n++;
        }
        for (int k = 0; k < 4; k++) {                 /* outer finger / thumb */
            double t = 0.1 + 0.24 * k;
            V d, f; double r;
            V A = edge >= 0 ? chain_at(&fingers[edge], t, &d, &f, &r) : chain_at(&thumb, t, &d, &f, &r);
            V s = nrm(cross(d, f)); if (s.z * zs < 0) s = mul(s, -1);
            pts[n] = A; outs[n] = s; n++;
        }
        for (int k = 0; k < n; k++) {
            V P = surf(pts[k], outs[k], leather_n);
            V nn = normal_at(P);
            V dir = k + 1 < n ? sub(surf(pts[k + 1], outs[k + 1], leather_n), P) : sub(P, surf(pts[k - 1], outs[k - 1], leather_n));
            dir = nrm(sub(dir, mul(nn, dot(dir, nn))));
            V q = nrm(cross(nn, dir));
            P = add(P, mul(nn, 0.4));
            lace(add(P, add(mul(q, 3.2), mul(dir, -3.0))), add(P, add(mul(q, -3.2), mul(dir, 3.0))), 17);
        }
        /* binding knot + two dangling tails from the heel, camera side (game-space gravity) */
        V K = surf(v(-6, 9, -4 + zs * 20), nrm(v(0.1, -0.4, zs)), leather_n);
        V down = to_local_dir(v(0, -1, 0)), right = to_local_dir(v(1, 0, 0));
        lace(add(K, mul(down, -2)), add(K, mul(right, 3)), 19);
        double Ls[2] = {24, 17};
        for (int j = 0; j < 2; j++) {
            V p = add(K, mul(right, 2.5 * j));
            V dir = nrm(add(down, mul(right, j ? 0.45 : -0.25)));
            for (int k = 0; k < 4; k++) {
                V q = add(p, mul(dir, Ls[j] / 4));
                lace(p, q, 19);
                dir = nrm(add(dir, mul(right, j ? -0.16 : 0.2)));
                p = q;
            }
        }
    }
    /* rolled cuff: a leather welt round the wrist opening */
    {
        V ring[19];
        for (int k = 0; k <= 18; k++) {
            double th = rad(20.0 * k);
            ring[k] = surf(v(-6 + 2 * c, 7, -2), v(cos(th), -0.25, sin(th)), leather_n);
        }
        for (int k = 0; k < 18; k++) cap(ring[k], ring[k + 1], 2.6, 2.6, v(1, 0, 0), 1.0, 21, LEATHER, 0);
    }
    /* welt stitching: two thread rows along every finger stall and the thumb */
    {
        static V pts[200];
        for (int i = 0; i < 4; i++)
            for (int sg = -1; sg <= 1; sg += 2) {
                int n = chain_row(&fingers[i], 0.06, 0.86, sg, 0.82, -0.45, pts, leather_n);
                dashed(pts, n, 2.0, 1.5, 0, 0.15);
            }
        for (int sg = -1; sg <= 1; sg += 2) {
            int n = chain_row(&thumb, 0.08, 0.86, sg, 0.8, -0.5, pts, leather_n);
            dashed(pts, n, 2.0, 1.5, 0, 0.15);
        }
        /* heel panel seam on the camera side, and the welt above the cuff */
        int n = 0;
        double zs = cam.z < 0 ? -1 : 1;
        for (double y = 12; y <= 50; y += 1.0) pts[n++] = surf(v(-6, y, -4 + zs * 12), nrm(v(-0.35, 0, zs)), leather_n);
        dashed(pts, n, 2.0, 1.5, 0, 0.15);
        n = 0;
        for (double th = -150; th <= 30; th += 3) { double a = rad(th); pts[n++] = surf(v(-6, 13, -2), v(cos(a), 0, sin(a)), leather_n); }
        dashed(pts, n, 2.0, 1.5, 0, 0.15);
        /* lace through the pocket (palm side), like the reference's palm lacing */
        /* stitching along each web slat */
        for (int k = 0; k < 3; k++) {
            double tt = 0.50 + 0.2 * k, ti = 0.30 + 0.24 * k;
            V A = chain_at(&thumb, tt, NULL, NULL, NULL), B = chain_at(&fingers[0], ti, NULL, NULL, NULL);
            n = 0;
            for (int j = 2; j <= 38; j++) {
                V M = add(A, mul(sub(B, A), j / 40.0));
                pts[n++] = add(M, add(mul(cam, 2.2), v(0, 2.0, 0)));
            }
            dashed(pts, n, 1.8, 1.4, 0, 0.0);
        }
    }
}

/* ------------------------------------------------------------------ render */
static V normal_at(V p) {
    const double e = 0.12;
    double dx = scene(add(p, v(e, 0, 0)), 0, 0) - scene(sub(p, v(e, 0, 0)), 0, 0);
    double dy = scene(add(p, v(0, e, 0)), 0, 0) - scene(sub(p, v(0, e, 0)), 0, 0);
    double dz = scene(add(p, v(0, 0, e)), 0, 0) - scene(sub(p, v(0, 0, e)), 0, 0);
    return nrm(v(dx, dy, dz));
}
static double ao_at(V p, V n) {
    double occ = 0, w = 1;
    for (int k = 1; k <= 5; k++) {
        double h = 2.6 * k;
        occ += (h - scene(add(p, mul(n, h)), 0, 0)) * w;
        w *= 0.7;
    }
    double a = 1 - occ * 0.045;
    return a < 0 ? 0 : (a > 1 ? 1 : a);
}

typedef struct { unsigned char r, g, b; } C3;
static const C3 LEA[4] = {{255, 245, 216}, {238, 211, 160}, {206, 162, 104}, {158, 110, 60}};
static const C3 LAC[4] = {{150, 242, 234}, {56, 194, 198}, {28, 138, 158}, {18, 100, 122}};
static const C3 THR[4] = {{255, 251, 238}, {244, 234, 208}, {216, 198, 160}, {182, 158, 116}};
static const C3 LEA_LINE = {100, 62, 28}, LAC_LINE = {12, 76, 94}, LEA_SEAM = {160, 112, 60};

/* value noise (leather mottling / painted tone edges), in glove space */
static double hash3(int x, int y, int z) {
    unsigned h = (unsigned)(x * 374761393 + y * 668265263 + z * 2147483647u);
    h = (h ^ (h >> 13)) * 1274126177u;
    return ((h ^ (h >> 16)) & 0xffffff) / (double)0xffffff;
}
static double vnoise(V p, double sc) {
    double x = p.x / sc, y = p.y / sc, z = p.z / sc;
    int X = (int)floor(x), Y = (int)floor(y), Z = (int)floor(z);
    double fx = x - X, fy = y - Y, fz = z - Z;
    fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
    double r = 0;
    for (int k = 0; k < 8; k++) {
        int a = k & 1, b = (k >> 1) & 1, cc = (k >> 2) & 1;
        r += hash3(X + a, Y + b, Z + cc) * (a ? fx : 1 - fx) * (b ? fy : 1 - fy) * (cc ? fz : 1 - fz);
    }
    return r;
}

int main(int argc, char **argv) {
    if (argc < 3) { fprintf(stderr, "usage: glove_sdf clench prefix [W H SS]\n"); return 1; }
    double clench = atof(argv[1]);
    int W = argc > 4 ? atoi(argv[3]) : 200, H = argc > 4 ? atoi(argv[4]) : 180, SS = argc > 5 ? atoi(argv[5]) : 4;
    double ox = argc > 7 ? atof(argv[6]) : 40, oy = argc > 7 ? atof(argv[7]) : 120;  /* wrist (pivot) in sprite px */

    /* glove axes in game space */
    double pd = rad(PALM_DOWN), tc = rad(TOWARD_CAM);
    GN = v(cos(tc) * cos(pd), -cos(tc) * sin(pd), sin(tc));
    GU = v(sin(pd), cos(pd), 0);
    GT = v(-sin(tc) * cos(pd), sin(tc) * sin(pd), cos(tc));
    if (!getenv("GLOVE_MIRROR") || atoi(getenv("GLOVE_MIRROR"))) GT = mul(GT, -1);  /* pinky side to camera (default) */
    build(clench);

    int w = W * SS, h = H * SS;
    float *Z = malloc(sizeof(float) * w * h);
    int *PART = malloc(sizeof(int) * w * h), *MAT = malloc(sizeof(int) * w * h);
    float *LAMB = malloc(sizeof(float) * w * h);
    unsigned char *fill = calloc((size_t)w * h * 4, 1), *ink = calloc((size_t)w * h * 4, 1), *lacem = calloc((size_t)w * h, 1);
    double br = rad(BONE_IDLE), cb = cos(br), sb = sin(br);
    V L = nrm(v(-0.45, 0.68, 0.58));
    V Lloc = to_local_dir(L), rayl = to_local_dir(v(0, 0, -1));
    V hl = nrm(add(Lloc, mul(rayl, -1)));

    for (int j = 0; j < h; j++)
        for (int i = 0; i < w; i++) {
            int idx = j * w + i;
            Z[idx] = -1e9; PART[idx] = -1; MAT[idx] = -1;
            double sx = (i + 0.5) / SS - ox, sy = oy - (j + 0.5) / SS;
            double gx = cb * sx - sb * sy, gy = sb * sx + cb * sy;     /* sprite -> game (bone at +40) */
            gx /= MODEL_SCALE; gy /= MODEL_SCALE;
            V o = v(dot(v(gx, gy, 150), GN), dot(v(gx, gy, 150), GU), dot(v(gx, gy, 150), GT));
            double t = 0; int hit = 0;
            for (int s = 0; s < 220 && t < 320; s++) {
                V p = add(o, mul(rayl, t));
                double d = scene(p, 0, 0);
                if (d < 0.02) { hit = 1; break; }
                t += d * 0.7 + 0.002;
            }
            if (!hit) continue;
            V p = add(o, mul(rayl, t));
            int part, mat; scene(p, &part, &mat);
            V n = normal_at(p);
            double ao = ao_at(p, n);
            double n1 = vnoise(p, 7.0), n2 = vnoise(add(p, v(31, 17, 5)), 2.4);
            /* painted, wobbly tone borders (the game's hand-shaded look) */
            double lam = dot(n, Lloc) + (mat == LEATHER ? 0.16 * (n1 - 0.5) + 0.06 * (n2 - 0.5) : 0.0);
            int tone = lam > 0.58 ? 0 : (lam > 0.02 ? 1 : 2);
            if (ao < 0.62 && tone < 3) tone++;
            if (ao < 0.34) tone = 3;
            const C3 *pal = mat == LACE ? LAC : (mat == STITCH ? THR : LEA);
            C3 col = pal[tone];
            double r = col.r, g = col.g, b = col.b;
            if (mat == LEATHER) {          /* leather mottling */
                double m = 1 + 0.07 * (n1 - 0.5) + 0.05 * (n2 - 0.5);
                r *= m; g *= m; b *= m;
            }
            /* hard-edged gloss blobs on lit leather / lace (as on the game's gloves) */
            double sp = pow(fmax(dot(n, hl), 0), mat == LACE ? 30 : 14) + (mat == LEATHER ? 0.12 * (n1 - 0.5) : 0);
            if (mat != STITCH && sp > 0.62) { double k = mat == LACE ? 0.55 : 0.45; r += (255 - r) * k; g += (255 - g) * k; b += (255 - b) * k; }
            fill[idx * 4 + 0] = (unsigned char)fmin(255, r);
            fill[idx * 4 + 1] = (unsigned char)fmin(255, g);
            fill[idx * 4 + 2] = (unsigned char)fmin(255, b);
            fill[idx * 4 + 3] = 255;
            LAMB[idx] = (float)lam;
            Z[idx] = (float)(150 - t);
            PART[idx] = part; MAT[idx] = mat;
            if (mat == LACE) lacem[idx] = 255;
        }

    /* interior ink: on the FRONT pixel of an occluding contour / material change; soft seams */
    /* interior line width follows the shading like the game's brushed lines: ~1.2 px in the light,
       up to ~2.1 px in shadow (seams stay thin) */
    int RMAX = (int)(2.1 * SS + 0.5);
    for (int j = 0; j < h; j++)
        for (int i = 0; i < w; i++) {
            int idx = j * w + i;
            if (PART[idx] < 0) continue;
            double shade = (0.45 - LAMB[idx]) / 0.9; shade = shade < 0 ? 0 : (shade > 1 ? 1 : shade);
            double rpx = (MAT[idx] == LACE ? 0.9 : 1.2 + 0.9 * shade) * SS;
            int R = (int)(rpx + 0.5); if (R > RMAX) R = RMAX;
            int RS = (int)(0.7 * SS + 0.5);   /* soft seams */
            double strength = 0; int seam = 0;
            for (int dj = -R; dj <= R; dj++)
                for (int di = -R; di <= R; di++) {
                    int d2 = di * di + dj * dj;
                    if (d2 > R * R) continue;
                    int ii = i + di, jj = j + dj;
                    if (ii < 0 || jj < 0 || ii >= w || jj >= h) continue;
                    int q = jj * w + ii;
                    if (PART[q] < 0) continue;
                    double dz = Z[idx] - Z[q];
                    if (MAT[idx] == STITCH || MAT[q] == STITCH) continue;
                    if (MAT[idx] == LACE && MAT[q] != LACE) strength = 1;
                    else if (MAT[idx] == LACE && PART[q] != PART[idx] && dz > 1.5) strength = 1;
                    else if (MAT[idx] == LEATHER && MAT[q] == LEATHER) {
                        if (dz > 4.0 || (PART[idx] >= 20 && PART[q] != PART[idx] && dz > 0.8)) strength = 1;
                        else if (d2 <= RS * RS && PART[q] != PART[idx] && PART[idx] < PART[q] && PART[q] < 10) seam = 1;
                    }
                }
            if (strength > 0) {
                C3 c = MAT[idx] == LACE ? LAC_LINE : LEA_LINE;
                ink[idx * 4 + 0] = c.r; ink[idx * 4 + 1] = c.g; ink[idx * 4 + 2] = c.b; ink[idx * 4 + 3] = 255;
            } else if (seam) {
                ink[idx * 4 + 0] = LEA_SEAM.r; ink[idx * 4 + 1] = LEA_SEAM.g; ink[idx * 4 + 2] = LEA_SEAM.b; ink[idx * 4 + 3] = 170;
            }
        }

    /* rim light: a pale band just inside the silhouette on the lit side */
    {
        int RR = (int)(1.7 * SS + 0.5);
        for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++) {
                int idx = j * w + i;
                if (MAT[idx] != LEATHER || LAMB[idx] < 0.12 || ink[idx * 4 + 3]) continue;
                int edge = 0;
                for (int dj = -RR; dj <= RR && !edge; dj++)
                    for (int di = -RR; di <= RR; di++) {
                        if (di * di + dj * dj > RR * RR) continue;
                        int ii = i + di, jj = j + dj;
                        if (ii < 0 || jj < 0 || ii >= w || jj >= h || PART[jj * w + ii] < 0) { edge = 1; break; }
                    }
                if (edge) {
                    for (int k = 0; k < 3; k++) fill[idx * 4 + k] = (unsigned char)(fill[idx * 4 + k] + (255 - fill[idx * 4 + k]) * 0.55);
                }
            }
    }
    /* where the pocket centre lands in the sprite (for fit checks / the with-ball version) */
    {
        V pc = POCKET_C;
        V gpos = add(add(mul(GN, pc.x), mul(GU, pc.y)), mul(GT, pc.z));
        gpos = mul(gpos, MODEL_SCALE);
        double sx = cb * gpos.x + sb * gpos.y, sy = -sb * gpos.x + cb * gpos.y;
        printf("pocket %.1f %.1f\n", ox + sx, oy - sy);
    }
    char fn[1024];
    FILE *fo;
    snprintf(fn, sizeof fn, "%s_fill.rgba", argv[2]); fo = fopen(fn, "wb"); fwrite(fill, 1, (size_t)w * h * 4, fo); fclose(fo);
    snprintf(fn, sizeof fn, "%s_ink.rgba", argv[2]); fo = fopen(fn, "wb"); fwrite(ink, 1, (size_t)w * h * 4, fo); fclose(fo);
    snprintf(fn, sizeof fn, "%s_lace.a", argv[2]); fo = fopen(fn, "wb"); fwrite(lacem, 1, (size_t)w * h, fo); fclose(fo);
    return 0;
}
