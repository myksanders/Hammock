/*
 * Writes hammock-test-cmyk.icc: an invented CMYK printer profile for Hammock's tests (no real press's data: the ECI
 * profiles users print with may not be shipped, decision W). Simple naive ink formulas, with grey component
 * replacement so neutral greys use black ink, are enough to check that colours go through a profile. Also writes
 * hammock-test-rgb.icc, LittleCMS's sRGB, for a profile that isn't CMYK.
 *
 * Build against LittleCMS 2 (tools/build-lcms.sh fetches the source):
 *   cc -O2 -I<lcms>/include make-test-profile.c <lcms>/src/*.c -lm -o make-test-profile && ./make-test-profile
 */
#include <lcms2.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>

static cmsHTRANSFORM toLab, fromLab;

/* CMYK -> sRGB -> Lab: the press as a naive ink model. */
static int ForwardSampler(const cmsUInt16Number in[], cmsUInt16Number out[], void *cargo)
{
    double c = in[0] / 65535.0, m = in[1] / 65535.0, y = in[2] / 65535.0, k = in[3] / 65535.0;
    double rgb[3] = { (1 - c) * (1 - k), (1 - m) * (1 - k), (1 - y) * (1 - k) };
    cmsCIELab lab;
    (void)cargo;
    cmsDoTransform(toLab, rgb, &lab, 1);
    cmsFloat2LabEncoded(out, &lab);
    return 1;
}

/* Lab -> sRGB -> CMYK, with the grey part of each colour printed in black. */
static int ReverseSampler(const cmsUInt16Number in[], cmsUInt16Number out[], void *cargo)
{
    cmsCIELab lab;
    double rgb[3], c, m, y, k;
    (void)cargo;
    cmsLabEncoded2Float(&lab, in);
    cmsDoTransform(fromLab, &lab, rgb, 1);
    c = 1 - fmin(fmax(rgb[0], 0), 1);
    m = 1 - fmin(fmax(rgb[1], 0), 1);
    y = 1 - fmin(fmax(rgb[2], 0), 1);
    k = fmin(c, fmin(m, y));
    if (k < 1) {
        c = (c - k) / (1 - k);
        m = (m - k) / (1 - k);
        y = (y - k) / (1 - k);
    } else {
        c = m = y = 0;
    }
    out[0] = (cmsUInt16Number)lround(c * 65535);
    out[1] = (cmsUInt16Number)lround(m * 65535);
    out[2] = (cmsUInt16Number)lround(y * 65535);
    out[3] = (cmsUInt16Number)lround(k * 65535);
    return 1;
}

static cmsPipeline *Table(int inputs, int outputs, int points, cmsSAMPLER16 sampler)
{
    cmsPipeline *pipeline = cmsPipelineAlloc(0, inputs, outputs);
    cmsStage *clut = cmsStageAllocCLut16bit(0, points, inputs, outputs, NULL);
    cmsStageSampleCLut16bit(clut, sampler, NULL, 0);
    /* The ICC table format wants curves on either side of the table: identity ones here. */
    cmsPipelineInsertStage(pipeline, cmsAT_END, cmsStageAllocToneCurves(0, inputs, NULL));
    cmsPipelineInsertStage(pipeline, cmsAT_END, clut);
    cmsPipelineInsertStage(pipeline, cmsAT_END, cmsStageAllocToneCurves(0, outputs, NULL));
    return pipeline;
}

static void Report(cmsContext context, cmsUInt32Number code, const char *text)
{
    (void)context;
    fprintf(stderr, "LittleCMS error %u: %s\n", code, text);
}

int main(void)
{
    cmsHPROFILE srgb = cmsCreate_sRGBProfile(), lab = cmsCreateLab4Profile(NULL), profile;
    cmsPipeline *forward, *reverse;
    cmsMLU *text;
    cmsUInt32Number size = 0;
    FILE *file;
    void *bytes;

    cmsSetLogErrorHandler(Report);
    toLab = cmsCreateTransform(srgb, TYPE_RGB_DBL, lab, TYPE_Lab_DBL, INTENT_RELATIVE_COLORIMETRIC, 0);
    fromLab = cmsCreateTransform(lab, TYPE_Lab_DBL, srgb, TYPE_RGB_DBL, INTENT_RELATIVE_COLORIMETRIC, 0);

    profile = cmsCreateProfilePlaceholder(0);
    cmsSetProfileVersion(profile, 4.3);
    cmsSetDeviceClass(profile, cmsSigOutputClass);
    cmsSetColorSpace(profile, cmsSigCmykData);
    cmsSetPCS(profile, cmsSigLabData);
    cmsSetHeaderRenderingIntent(profile, INTENT_PERCEPTUAL);

    text = cmsMLUalloc(0, 1);
    cmsMLUsetASCII(text, "en", "US", "Hammock test CMYK");
    cmsWriteTag(profile, cmsSigProfileDescriptionTag, text);
    cmsMLUsetASCII(text, "en", "US", "Invented for Hammock's tests. MIT licence, as Hammock.");
    cmsWriteTag(profile, cmsSigCopyrightTag, text);
    cmsMLUfree(text);
    cmsWriteTag(profile, cmsSigMediaWhitePointTag, cmsD50_XYZ());

    forward = Table(4, 3, 9, ForwardSampler);
    reverse = Table(3, 4, 17, ReverseSampler);
    cmsWriteTag(profile, cmsSigAToB0Tag, forward);
    cmsWriteTag(profile, cmsSigAToB1Tag, forward);
    cmsWriteTag(profile, cmsSigBToA0Tag, reverse);
    cmsWriteTag(profile, cmsSigBToA1Tag, reverse);

    cmsSaveProfileToMem(profile, NULL, &size);
    bytes = malloc(size);
    cmsSaveProfileToMem(profile, bytes, &size);
    file = fopen("hammock-test-cmyk.icc", "wb");
    fwrite(bytes, 1, size, file);
    fclose(file);
    printf("Wrote hammock-test-cmyk.icc (%u bytes)\n", size);

    size = 0;
    cmsSaveProfileToMem(srgb, NULL, &size);
    bytes = realloc(bytes, size);
    cmsSaveProfileToMem(srgb, bytes, &size);
    file = fopen("hammock-test-rgb.icc", "wb");
    fwrite(bytes, 1, size, file);
    fclose(file);
    printf("Wrote hammock-test-rgb.icc (%u bytes)\n", size);
    return 0;
}
