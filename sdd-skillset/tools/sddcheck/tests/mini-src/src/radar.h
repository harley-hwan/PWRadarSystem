#ifndef MR_RADAR_H
#define MR_RADAR_H
#include <stdint.h>
#define MR_MAX_CELLS 1024

typedef float mr_real;

typedef struct MR_Engine {
    uint32_t n_cells;      /* number of range cells */
    mr_real* power;        /* power map */
    uint8_t* hit;          /* detection map */
    double pfa;            /* design false-alarm probability */
    void (*on_detect)(int cell);
} MR_Engine;

typedef enum { MR_OK = 0, MR_ERR_ARG = -1 } MR_Status;

MR_Status mr_compress(MR_Engine* e);
int mr_detect(MR_Engine* e);

#endif
