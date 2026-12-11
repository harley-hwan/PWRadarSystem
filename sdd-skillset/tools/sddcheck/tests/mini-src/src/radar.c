#include "radar.h"
#include <math.h>
#include <string.h>

/* Hamming window */
static void mr_window_fill(mr_real* w, uint32_t n)
{
    for (uint32_t i = 0; i < n; i++)
        w[i] = (mr_real)(0.54 - 0.46 * cos(2.0 * 3.141592653589793 * i / (n - 1)));
}

MR_Status mr_compress(MR_Engine* e)
{
    mr_real win[64];
    if (!e || e->n_cells > MR_MAX_CELLS) return MR_ERR_ARG;
    mr_window_fill(win, 64);
    memset(e->hit, 0, e->n_cells);
    return MR_OK;
}

static double mr_cfar_alpha(uint32_t n, double pfa)
{
    return n * (pow(pfa, -1.0 / n) - 1.0);
}

int mr_detect(MR_Engine* e)
{
    int hits = 0;
    double a = mr_cfar_alpha(16, e->pfa);
    for (uint32_t i = 1; i + 1 < e->n_cells; i++) {
        double z = 0.5 * (e->power[i - 1] + e->power[i + 1]);
        if (e->power[i] > a * z) {
            e->hit[i] = 1;
            hits++;
            if (e->on_detect) e->on_detect((int)i);
        }
    }
    return hits;
}

/* 매크로를 거친 호출(색인기 시험용) */
#define MR_FILL(w, n) mr_window_fill((w), (n))

void mr_prepare(mr_real* w)
{
    MR_FILL(w, 64);
}
