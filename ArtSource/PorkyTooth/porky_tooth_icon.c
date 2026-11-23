/* Prince Porky's tooth icon renderer (see porky_tooth_icon.py, which compiles and drives this).
 *
 * Sibling of ArtSource/GoldTeeth/gold_tooth_icon.c: same molar pose, frame, toon-band
 * shading and outline rules, but
 *   - pearly white enamel (Porky's teeth are white) with symmetric, "perfect" cusps
 *     and calm, polished bands (no brushed noise on the enamel),
 *   - a gold coronet collar around the neck (crown points facing the chewing surface),
 *   - a scalloped gold bezel holding a sky-blue cabochon, like the brooch on his hat,
 *   - enamel outlined in Porky's own dark-green line art, gold in the gold umber,
 *   - drawn smaller in the frame (scale arg): Porky is smaller than most combatants.
 *
 * args: out.raw size tilt_deg angle_deg outline_max_px ss margin_px scale
 * stdout: "glint x y gem x y" in final-size pixel coords
 */
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

typedef struct { double x, y, z; } v3;
static v3 V(double x, double y, double z) { v3 r = {x, y, z}; return r; }
static v3 add(v3 a, v3 b) { return V(a.x + b.x, a.y + b.y, a.z + b.z); }
static v3 sub(v3 a, v3 b) { return V(a.x - b.x, a.y - b.y, a.z - b.z); }
static v3 mul(v3 a, double s) { return V(a.x * s, a.y * s, a.z * s); }
static double dot(v3 a, v3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
static double len(v3 a) { return sqrt(dot(a, a)); }
static v3 norm(v3 a) { return mul(a, 1.0 / len(a)); }
static v3 cross(v3 a, v3 b) { return V(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x); }
static double clampd(double x, double a, double b) { return x < a ? a : x > b ? b : x; }

static double smin(double a, double b, double k) {
    double h = clampd(0.5 + 0.5 * (b - a) / k, 0, 1);
    return b + (a - b) * h - k * h * (1 - h);
}
static double smax(double a, double b, double k) { return -smin(-a, -b, k); }

static double cone_capsule(v3 p, v3 a, v3 b, double ra, double rb) {
    v3 pa = sub(p, a), ba = sub(b, a);
    double h = clampd(dot(pa, ba) / dot(ba, ba), 0, 1);
    return len(sub(pa, mul(ba, h))) - (ra + (rb - ra) * h);
}

/* ---- the tooth itself (enamel), tooth space: +y = crown, roots toward -y ---- */
static double enamel_sdf(v3 q) {
    double x = q.x, y = q.y, z = q.z;
    double cy = 0.28, yc = clampd(y - cy, -0.4, 0.3);
    double rx = 0.60 + 0.06 * yc, rz = 0.52 + 0.05 * yc, ry = 0.38, e = 2.4;
    double v = pow(pow(fabs(x / rx), e) + pow(fabs((y - cy) / ry), e) + pow(fabs(z / rz), e), 1 / e);
    double d = (v - 1) * 0.30;
    /* perfect: four identical, evenly placed cusps */
    for (int i = 0; i < 4; i++) {
        v3 c = V((i & 1 ? 1 : -1) * 0.27, 0.50, (i & 2 ? 1 : -1) * 0.24);
        d = smin(d, len(sub(q, c)) - 0.285, 0.14);
    }
    double groove = fmin(fabs(x), fabs(z)) - 0.03;
    double carve = fmax(groove, -(y - 0.50));
    d = smax(d, -carve, 0.06);
    /* mirror-symmetric roots (gold tooth has slightly uneven ones) */
    v3 qr = V(fabs(x), y, z * 0.62);
    double r = cone_capsule(qr, V(0.35, 0.10, 0), V(0.37, -0.36, 0.0), 0.26, 0.19);
    r = smin(r, cone_capsule(qr, V(0.37, -0.36, 0.0), V(0.315, -0.84, 0.0), 0.19, 0.05), 0.10);
    d = smin(d, r, 0.18);
    double arch = cone_capsule(V(x, y, 0), V(0, -0.20, 0), V(0, -1.6, 0), 0.10, 0.16);
    d = smax(d, -arch, 0.05);
    return d;
}

/* collar / gem parameters (gem position found at start-up) */
static const double YB = 0.07, CHW = 0.06, CTH = 0.042; /* collar centre y, half-height, thickness */
static const int NPTS = 8;                               /* coronet points around the neck */
static v3 GEM_C;                                          /* gem seat on the enamel surface */
static double GEM_S;                                      /* +1/-1: which tooth-z face shows */
static v3 TIPS[16];

static void init_tips(void) {
    for (int i = 0; i < NPTS; i++) {
        double a = (i - 0.25) * 2 * M_PI / NPTS, y = YB + CHW + 0.12 + 0.025, lo = 0, hi = 1.2;
        for (int it = 0; it < 40; it++) {
            double m = 0.5 * (lo + hi);
            if (enamel_sdf(V(cos(a) * m, y, sin(a) * m)) - CTH < 0) lo = m; else hi = m;
        }
        TIPS[i] = V(cos(a) * (lo - 0.005), y, sin(a) * (lo - 0.005));
    }
}

/* material: 0 enamel, 1 gold, 2 gem */
static double tooth_sdf_m(v3 q, int *mat) {
    double de = enamel_sdf(q);
    /* coronet collar: a shell grown out of the enamel, flat bottom edge, pointed top edge */
    double th = atan2(q.z, q.x);
    double tri = fabs(fmod(th * NPTS / (2 * M_PI) + 100.25, 1.0) * 2 - 1); /* 1 at point, 0 at valley */
    double top = YB + CHW + 0.12 * pow(tri, 1.4);
    double band = fmax(-(q.y - (YB - CHW)), q.y - top);
    double dc = smax(de - CTH, band, 0.012);
    /* little gold balls on the coronet tips (positions precomputed in init_tips) */
    double db = 1e9;
    for (int i = 0; i < NPTS; i++) db = fmin(db, len(sub(q, TIPS[i])) - 0.04);
    dc = fmin(dc, db);
    /* bezel: scalloped gold disk around the gem, axis = tooth z */
    v3 g = sub(q, GEM_C);
    double ax = g.z * GEM_S;
    double rr = hypot(g.x, g.y);
    double phi = atan2(g.y, g.x);
    double R = 0.20 + 0.028 * cos(10 * phi);
    double dbz = smax(rr - R, fabs(ax - 0.015) - 0.05, 0.02);
    dc = smin(dc, dbz, 0.015);
    /* gem: domed cabochon */
    double dg = len(V(g.x, g.y, (ax - 0.035) * 1.3)) / 1.3 - 0.118;
    dg = fmax(dg, -(ax - 0.0));
    double d = fmin(de, dc);
    int m = de <= dc ? 0 : 1;
    if (dg < d) { d = dg; m = 2; }
    if (mat) *mat = m;
    return d;
}

static v3 RX, RY, RZ;
static v3 to_tooth(v3 p) { return V(dot(p, RX), dot(p, RY), dot(p, RZ)); }
static double f(v3 p) { return tooth_sdf_m(to_tooth(p), 0); }
static double fm(v3 p, int *m) { return tooth_sdf_m(to_tooth(p), m); }

static int march(double px, double py, double *t_out) {
    double t = 0;
    for (int i = 0; i < 220; i++) {
        double d = f(V(px, py, 3.0 - t));
        if (d < 0.0008) { *t_out = t; return 1; }
        t += d * 0.8;
        if (t > 6) break;
    }
    *t_out = 1e9;
    return 0;
}

/* palettes: deep, shade, body, lit, shine */
static const double G_LIT[3] = {255, 226, 84}, G_BODY[3] = {250, 182, 30}, G_SHADE[3] = {196, 112, 10},
                    G_DEEP[3] = {150, 72, 6}, G_SHINE[3] = {255, 252, 210};
/* pearl enamel: white with a faint green-cream warmth like Porky's teeth (255,255,247),
 * cool lavender shade (his royal purple) and a pink-pearl sheen */
static const double E_LIT[3] = {255, 255, 252}, E_BODY[3] = {242, 244, 234}, E_SHADE[3] = {206, 200, 222},
                    E_DEEP[3] = {160, 150, 188}, E_PEARL[3] = {252, 228, 240}, E_MINT[3] = {226, 246, 238};
/* gem: sky blue from his hat brooch (64,176,224) */
static const double B_LIT[3] = {150, 222, 252}, B_BODY[3] = {64, 176, 228}, B_SHADE[3] = {28, 110, 190},
                    B_DEEP[3] = {20, 64, 140};
static const double V3W[3] = {255, 255, 255}, RIM_E[3] = {255, 255, 255}, RIM_G[3] = {255, 244, 168};
static const double OUT_LIT[3] = {136, 76, 0}, OUT_DARK[3] = {92, 38, 0};   /* gold */
static const double OUTE_LIT[3] = {58, 124, 18}, OUTE_DARK[3] = {30, 82, 6}; /* Porky green line art */
static const double OUTB[3] = {16, 52, 120};                                /* gem seat line */

static void mix(double *c, const double *b, double t) {
    t = clampd(t, 0, 1);
    for (int i = 0; i < 3; i++) c[i] += (b[i] - c[i]) * t;
}
static double hash2(int x, int y) {
    unsigned h = (unsigned)x * 374761393u + (unsigned)y * 668265263u;
    h = (h ^ (h >> 13)) * 1274126177u;
    return ((h ^ (h >> 16)) & 0xffffff) / (double)0xffffff;
}
static double vnoise(double x, double y) {
    int xi = (int)floor(x), yi = (int)floor(y);
    double fx = x - xi, fy = y - yi;
    fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
    double a = hash2(xi, yi), b = hash2(xi + 1, yi), c = hash2(xi, yi + 1), d = hash2(xi + 1, yi + 1);
    return (a + (b - a) * fx) + ((c + (d - c) * fx) - (a + (b - a) * fx)) * fy;
}
static double brush(double sx, double sy) {
    return (vnoise(sx * 9, sy * 9) * 0.65 + vnoise(sx * 23 + 7, sy * 23 + 3) * 0.35) * 2 - 1;
}
static double step_(double x, double e, double w) { return clampd((x - e) / w + 0.5, 0, 1); }

static void edt1(const double *f, int n, double *d, int *v, double *z) {
    int k = 0;
    v[0] = 0; z[0] = -1e30; z[1] = 1e30;
    for (int q = 1; q < n; q++) {
        double s;
        for (;;) {
            s = ((f[q] + (double)q * q) - (f[v[k]] + (double)v[k] * v[k])) / (2.0 * q - 2.0 * v[k]);
            if (s <= z[k] && k > 0) k--; else break;
        }
        if (s <= z[k]) { v[0] = q; z[0] = -1e30; z[1] = 1e30; k = 0; continue; }
        k++; v[k] = q; z[k] = s; z[k + 1] = 1e30;
    }
    k = 0;
    for (int q = 0; q < n; q++) {
        while (z[k + 1] < q) k++;
        d[q] = (double)(q - v[k]) * (q - v[k]) + f[v[k]];
    }
}
static double *edt(const unsigned char *feat, int res) {
    long n = (long)res * res;
    double *g = malloc(n * sizeof(double)), *f = malloc(res * sizeof(double)), *d = malloc(res * sizeof(double));
    double *z = malloc((res + 1) * sizeof(double));
    int *v = malloc(res * sizeof(int));
    for (long k = 0; k < n; k++) g[k] = feat[k] ? 0 : 1e20;
    for (int i = 0; i < res; i++) {
        for (int j = 0; j < res; j++) f[j] = g[(long)j * res + i];
        edt1(f, res, d, v, z);
        for (int j = 0; j < res; j++) g[(long)j * res + i] = d[j];
    }
    for (int j = 0; j < res; j++) {
        edt1(g + (long)j * res, res, d, v, z);
        for (int i = 0; i < res; i++) g[(long)j * res + i] = sqrt(d[i]);
    }
    free(f); free(d); free(z); free(v);
    return g;
}

int main(int argc, char **argv) {
    if (argc < 9) { fprintf(stderr, "usage\n"); return 1; }
    const char *out = argv[1];
    int size = atoi(argv[2]);
    double tilt = atof(argv[3]) * M_PI / 180, ang = atof(argv[4]) * M_PI / 180;
    double outline_hi = atof(argv[5]), outline_lo = outline_hi * 0.5, outline_px = outline_hi;
    int ss = atoi(argv[6]);
    double margin = atof(argv[7]), scale = atof(argv[8]);

    RY = V(cos(tilt) * cos(ang), cos(tilt) * sin(ang), sin(tilt));
    RX = mul(norm(cross(RY, V(0, 0, 1))), -1);
    RZ = cross(RX, RY);

    init_tips();
    /* seat the gem on the collar face that looks at the camera */
    v3 cam = V(RX.z, RY.z, RZ.z); /* view +z in tooth space */
    GEM_S = cam.z >= 0 ? 1 : -1;
    {
        double lo = 0, hi = 1.2;
        for (int it = 0; it < 40; it++) {
            double m = 0.5 * (lo + hi);
            if (enamel_sdf(V(0, YB, GEM_S * m)) - CTH < 0) lo = m; else hi = m;
        }
        GEM_C = V(0, YB, GEM_S * lo);
    }

    double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9, t;
    int pr = 300;
    double pe = 1.8;
    for (int j = 0; j < pr; j++)
        for (int i = 0; i < pr; i++) {
            double px = ((i + 0.5) / pr * 2 - 1) * pe, py = -((j + 0.5) / pr * 2 - 1) * pe;
            if (march(px, py, &t)) {
                if (px < x0) x0 = px; if (px > x1) x1 = px;
                if (py < y0) y0 = py; if (py > y1) y1 = py;
            }
        }
    double half = fmax(x1 - x0, y1 - y0) / 2 + pe / pr;
    double usable = (size / 2.0 - margin - outline_px) * scale;
    double extent = half * (size / 2.0) / usable;
    double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;

    int res = size * ss;
    long n = (long)res * res;
    unsigned char *hit = calloc(n, 1), *matb = calloc(n, 1);
    double *depth = malloc(n * sizeof(double));
    double *col = calloc(n * 3, sizeof(double));
    double *ndl_buf = calloc(n, sizeof(double));
    v3 L = norm(V(-0.66, 0.62, 0.26)), Vv = V(0, 0, 1), H = norm(add(L, Vv));

    double best = -1, gbest = -1; int bi = 0, bj = 0, gi = 0, gj = 0;
    for (int j = 0; j < res; j++)
        for (int i = 0; i < res; i++) {
            long k = (long)j * res + i;
            double px = ((i + 0.5) / res * 2 - 1) * extent + cx, py = -((j + 0.5) / res * 2 - 1) * extent + cy;
            if (!march(px, py, &t)) { depth[k] = 1e9; continue; }
            hit[k] = 1;
            depth[k] = t;
            v3 p = V(px, py, 3.0 - t);
            int mat;
            fm(p, &mat);
            matb[k] = (unsigned char)mat;
            double e = 0.0012;
            v3 nn = norm(V(f(add(p, V(e, 0, 0))) - f(sub(p, V(e, 0, 0))),
                           f(add(p, V(0, e, 0))) - f(sub(p, V(0, e, 0))),
                           f(add(p, V(0, 0, e))) - f(sub(p, V(0, 0, e)))));
            double acc = 0;
            for (int s = 1; s <= 5; s++) {
                double h = 0.03 * s;
                acc += (h - f(add(p, mul(nn, h)))) / (1 << s);
            }
            double occ = 1 - clampd(1 - 6.0 * acc, 0, 1);
            double u = (px - (cx - half)) / (2 * half), vv = ((cy + half) - py) / (2 * half);
            double ndl = dot(nn, L);
            ndl_buf[k] = ndl;
            double kk = (ndl + 1) / 2 - 0.8 * (0.55 * u + 0.45 * vv - 0.5);
            double *c = col + k * 3;
            double sx = (i + 0.5) / res, sy = (j + 0.5) / res, wob = brush(sx, sy);
            v3 rf = sub(mul(nn, 2 * nn.z), Vv);
            double facing = clampd((nn.z - 0.15) / 0.2, 0, 1);
            double spec = pow(clampd(dot(nn, H), 0, 1), 30);
            const double *P[5];
            double wb;
            if (mat == 1) { P[0] = G_DEEP; P[1] = G_SHADE; P[2] = G_BODY; P[3] = G_LIT; P[4] = G_SHINE; wb = 1.0; }
            else if (mat == 2) { P[0] = B_DEEP; P[1] = B_SHADE; P[2] = B_BODY; P[3] = B_LIT; P[4] = V3W; wb = 0.0; }
            else { P[0] = E_DEEP; P[1] = E_SHADE; P[2] = E_BODY; P[3] = E_LIT; P[4] = V3W; wb = 0.25; } /* polished */
            double kb = kk + 0.035 * wob * wb;
            memcpy(c, P[0], 3 * sizeof(double));
            mix(c, P[1], step_(kb, 0.30, 0.012));
            mix(c, P[2], step_(kb, 0.52, 0.012));
            mix(c, P[3], step_(kb, 0.78, 0.012));
            double hy = rf.y + 0.05 * wob * wb - 0.10 * (0.55 * u + 0.45 * vv - 0.5);
            if (mat == 0) {
                /* pearl: mint sheen above the horizon, no dark band; pink bounce on the shadow rim */
                mix(c, E_MINT, step_(hy, 0.12, 0.012) * step_(-hy, -0.30, 0.012) * 0.25 * facing);
                mix(c, E_SHADE, step_(occ, 0.22, 0.03) * 0.8);
                mix(c, E_DEEP, step_(occ, 0.48, 0.03) * 0.8);
                double fres = pow(1 - clampd(nn.z, 0, 1), 2);
                mix(c, E_PEARL, step_(fres * step_(-ndl, 0.05, 0.3), 0.35, 0.02) * 0.7);
            } else if (mat == 1) {
                mix(c, G_SHADE, step_(-hy, 0.02, 0.01) * step_(hy, -0.16, 0.01) * 0.85 * facing);
                mix(c, G_LIT, step_(hy, 0.30, 0.012) * 0.7 * facing);
                mix(c, G_SHADE, step_(occ, 0.22, 0.03) * 0.9);
                mix(c, G_DEEP, step_(occ, 0.45, 0.03));
            } else {
                /* gem: dark facet top-left (refraction), bright caustic bottom-right */
                double cu = 0.55 * nn.x - 0.45 * nn.y;
                mix(c, B_LIT, step_(cu, 0.35, 0.02) * 0.9);
            }
            /* enamel is satin, not chrome: smaller highlight shapes, no white core */
            double s1 = mat == 0 ? 0.62 : 0.42, s2 = mat == 0 ? 2.0 : 0.76;
            mix(c, P[4], step_(spec + 0.03 * wob * wb, s1, 0.02) * (mat == 0 ? 0.7 : 1.0));
            mix(c, V3W, step_(spec, s2, 0.02));
            if (mat == 0 && nn.z > 0.55 && to_tooth(p).y > 0.62 && spec > best) { best = spec; bi = i; bj = j; }
            if (mat == 2 && spec > gbest) { gbest = spec; gi = i; gj = j; }
        }

    /* inner contours: depth jumps and material boundaries */
    unsigned char *edge = calloc(n, 1), *outside = calloc(n, 1), *gold = calloc(n, 1);
    for (long k = 0; k < n; k++) { outside[k] = !hit[k]; gold[k] = hit[k] && matb[k] == 1; }
    for (int j = 1; j < res - 1; j++)
        for (int i = 1; i < res - 1; i++) {
            long k = (long)j * res + i;
            if (!hit[k]) continue;
            double d = depth[k], m = 0;
            long nb[4] = {k - 1, k + 1, k - res, k + res};
            for (int q = 0; q < 4; q++) {
                if (!hit[nb[q]]) continue;
                m = fmax(m, fabs(depth[nb[q]] - d));
                /* draw the material line on the gold side (enamel/gold) or the gold side (gold/gem) */
                if (matb[nb[q]] != matb[k] && matb[k] == 1) m = 1;
            }
            if (m > 0.05) edge[k] = 1;
        }
    double *d_obj = edt(hit, res), *d_out = edt(outside, res), *d_edge = edt(edge, res), *d_gold = edt(gold, res);

    unsigned char *rgba = calloc(n * 4, 1);
    for (int j = 0; j < res; j++)
        for (int i = 0; i < res; i++) {
            long k = (long)j * res + i;
            unsigned char *o = rgba + k * 4;
            double sx = (i + 0.5) / res, sy = (j + 0.5) / res;
            /* diagonal measured across the tooth's own box, not the (bigger) frame */
            double tx = (sx - 0.5) / scale + 0.5, ty = (sy - 0.5) / scale + 0.5;
            double diag = clampd((0.55 * tx + 0.45 * ty - 0.25) / 0.55, 0, 1);
            int m = hit[k] ? matb[k] : -1;
            double oc[3], og[3];
            memcpy(og, OUT_LIT, sizeof og); mix(og, OUT_DARK, diag);
            memcpy(oc, OUTE_LIT, sizeof oc); mix(oc, OUTE_DARK, diag);
            if (hit[k]) {
                double c[3];
                memcpy(c, col + k * 3, sizeof c);
                double din = d_out[k] / ss;
                double rim = clampd(1.3 - din, 0, 1) * clampd((ndl_buf[k] - 0.15) / 0.3, 0, 1) * (1 - diag);
                mix(c, m == 1 ? RIM_G : RIM_E, rim * (m == 0 ? 0.4 : 0.85));
                double wi = (0.5 + 0.55 * diag) * ss;
                const double *lc = m == 1 ? og : m == 2 ? OUTB : oc;
                /* contour lines that border gold are drawn in gold umber */
                if (m != 1 && d_gold[k] < 2.5 * ss) lc = og;
                mix(c, lc, clampd(wi - d_edge[k] + 0.5, 0, 1));
                for (int q = 0; q < 3; q++) o[q] = (unsigned char)lround(c[q]);
                o[3] = 255;
                continue;
            }
            double w = (outline_lo + (outline_hi - outline_lo) * diag) * ss;
            if (d_obj[k] <= w) {
                /* outline colour follows the material it wraps */
                const double *lc = d_gold[k] <= d_obj[k] + 0.6 * ss ? og : oc;
                for (int q = 0; q < 3; q++) o[q] = (unsigned char)lround(lc[q]);
                o[3] = 255;
            }
        }

    FILE *fp = fopen(out, "wb");
    fwrite(rgba, 1, n * 4, fp);
    fclose(fp);
    printf("glint %.2f %.2f gem %.2f %.2f\n", (bi + 0.5) / ss, (bj + 0.5) / ss, (gi + 0.5) / ss, (gj + 0.5) / ss);
    return 0;
}
