// Plugin nativo de Unity para macOS (MatteStudioCamera.bundle): entrega los fotogramas de Matte Studio
// a la Camera Extension "Matte Studio Camera" por su stream de entrada (sink), con la API C de
// CoreMediaIO. Lo usa Assets/Shared/Scripts/MacVirtualCamera.cs.
//
//   MatteStudioCamera_Open(name)   busca la cámara, su sink y su source, y arranca el sink.
//   MatteStudioCamera_Send(...)    un fotograma UYVY ('2vuy'), filas de arriba abajo.
//   MatteStudioCamera_Clients()    cuántas aplicaciones leen la cámara (-1: no se sabe).
//   MatteStudioCamera_Close()      para el sink.
// Todo desde el hilo principal de Unity.

#import <CoreMediaIO/CMIOHardware.h>
#import <CoreMedia/CoreMedia.h>
#import <CoreVideo/CoreVideo.h>
#import <Foundation/Foundation.h>
#include <stdbool.h>
#include <string.h>

// Selector de la propiedad que publica la extensión ("4cc_vcon_glob_0000").
static const CMIOObjectPropertySelector ClientsSelector = 'vcon';

static CMIOObjectID gDevice, gSink, gSource;
static CMSimpleQueueRef gQueue;
static CVPixelBufferPoolRef gPool;
static CMVideoFormatDescriptionRef gFormat;
static int gWidth, gHeight;

static CMIOObjectPropertyAddress Address(CMIOObjectPropertySelector selector)
{
    CMIOObjectPropertyAddress address = { selector, kCMIOObjectPropertyScopeGlobal, 0 };
    return address;
}

// Lista de objetos (dispositivos o streams) de una propiedad. Hay que liberar con free().
static CMIOObjectID *CopyObjects(CMIOObjectID owner, CMIOObjectPropertySelector selector, UInt32 *count)
{
    CMIOObjectPropertyAddress address = Address(selector);
    UInt32 size = 0, used = 0;
    *count = 0;
    if (CMIOObjectGetPropertyDataSize(owner, &address, 0, NULL, &size) != noErr || size == 0) return NULL;
    CMIOObjectID *objects = malloc(size);
    if (CMIOObjectGetPropertyData(owner, &address, 0, NULL, size, &used, objects) != noErr)
    {
        free(objects);
        return NULL;
    }
    *count = used / sizeof(CMIOObjectID);
    return objects;
}

static bool HasName(CMIOObjectID object, const char *name)
{
    CMIOObjectPropertyAddress address = Address(kCMIOObjectPropertyName);
    CFStringRef value = NULL;
    UInt32 used = 0;
    if (CMIOObjectGetPropertyData(object, &address, 0, NULL, sizeof(value), &used, &value) != noErr || value == NULL)
        return false;
    char buffer[256];
    bool same = CFStringGetCString(value, buffer, sizeof(buffer), kCFStringEncodingUTF8) && strcmp(buffer, name) == 0;
    CFRelease(value);
    return same;
}

static UInt32 Direction(CMIOStreamID stream)
{
    CMIOObjectPropertyAddress address = Address(kCMIOStreamPropertyDirection);
    UInt32 direction = 1, used = 0;
    CMIOObjectGetPropertyData(stream, &address, 0, NULL, sizeof(direction), &used, &direction);
    return direction;
}

static void QueueAltered(CMIOStreamID stream, void *token, void *refCon) {}

void MatteStudioCamera_Close(void);

bool MatteStudioCamera_Open(const char *deviceName)
{
    MatteStudioCamera_Close();

    UInt32 count = 0;
    CMIOObjectID *devices = CopyObjects(kCMIOObjectSystemObject, kCMIOHardwarePropertyDevices, &count);
    for (UInt32 i = 0; i < count && gDevice == 0; i++)
        if (HasName(devices[i], deviceName)) gDevice = devices[i];
    free(devices);
    if (gDevice == 0) return false; // no instalada (o aún no la ha publicado el sistema)

    // Dirección 1 = entrada (lo que leen las aplicaciones), 0 = salida (el sink).
    CMIOStreamID *streams = CopyObjects(gDevice, kCMIODevicePropertyStreams, &count);
    for (UInt32 i = 0; i < count; i++)
    {
        if (Direction(streams[i]) == 0) gSink = streams[i];
        else if (gSource == 0) gSource = streams[i];
    }
    free(streams);
    if (gSink == 0
        || CMIOStreamCopyBufferQueue(gSink, QueueAltered, NULL, &gQueue) != noErr
        || CMIODeviceStartStream(gDevice, gSink) != noErr)
    {
        MatteStudioCamera_Close();
        return false;
    }
    return true;
}

static bool EnsurePool(int width, int height)
{
    if (gPool != NULL && width == gWidth && height == gHeight) return true;
    if (gPool != NULL) CVPixelBufferPoolRelease(gPool);
    if (gFormat != NULL) CFRelease(gFormat);
    gPool = NULL;
    gFormat = NULL;
    NSDictionary *attributes = @{
        (id)kCVPixelBufferWidthKey: @(width),
        (id)kCVPixelBufferHeightKey: @(height),
        (id)kCVPixelBufferPixelFormatTypeKey: @(kCVPixelFormatType_422YpCbCr8),
        (id)kCVPixelBufferIOSurfacePropertiesKey: @{},
    };
    if (CVPixelBufferPoolCreate(kCFAllocatorDefault, NULL, (__bridge CFDictionaryRef)attributes, &gPool) != kCVReturnSuccess)
        return false;
    gWidth = width;
    gHeight = height;
    return true;
}

bool MatteStudioCamera_Send(const uint8_t *uyvy, int width, int height, int bytesPerRow)
{
    if (gQueue == NULL) return false;
    // La extensión aún no ha recogido el anterior: se salta este (no se acumula retraso).
    if (CMSimpleQueueGetCount(gQueue) >= CMSimpleQueueGetCapacity(gQueue)) return true;
    if (!EnsurePool(width, height)) return true;

    CVPixelBufferRef pixels = NULL;
    if (CVPixelBufferPoolCreatePixelBuffer(kCFAllocatorDefault, gPool, &pixels) != kCVReturnSuccess) return true;
    CVPixelBufferLockBaseAddress(pixels, 0);
    uint8_t *destination = CVPixelBufferGetBaseAddress(pixels);
    size_t destinationRow = CVPixelBufferGetBytesPerRow(pixels);
    for (int y = 0; y < height; y++)
        memcpy(destination + y * destinationRow, uyvy + (size_t)y * bytesPerRow, (size_t)bytesPerRow);
    CVPixelBufferUnlockBaseAddress(pixels, 0);
    // BT.601 de rango limitado, como lo calcula el shader PackYuv422.
    CVBufferSetAttachment(pixels, kCVImageBufferYCbCrMatrixKey, kCVImageBufferYCbCrMatrix_ITU_R_601_4, kCVAttachmentMode_ShouldPropagate);
    CVBufferSetAttachment(pixels, kCVImageBufferColorPrimariesKey, kCVImageBufferColorPrimaries_ITU_R_709_2, kCVAttachmentMode_ShouldPropagate);
    CVBufferSetAttachment(pixels, kCVImageBufferTransferFunctionKey, kCVImageBufferTransferFunction_ITU_R_709_2, kCVAttachmentMode_ShouldPropagate);

    if (gFormat == NULL)
        CMVideoFormatDescriptionCreateForImageBuffer(kCFAllocatorDefault, pixels, &gFormat);
    CMSampleTimingInfo timing = {
        .duration = CMTimeMake(1, 30),
        .presentationTimeStamp = CMClockGetTime(CMClockGetHostTimeClock()),
        .decodeTimeStamp = kCMTimeInvalid,
    };
    CMSampleBufferRef sample = NULL;
    OSStatus status = gFormat == NULL ? -1 : CMSampleBufferCreateForImageBuffer(kCFAllocatorDefault, pixels, true, NULL, NULL, gFormat, &timing, &sample);
    CVPixelBufferRelease(pixels);
    if (status != noErr || sample == NULL) return true;
    // La cola se queda la referencia; CoreMediaIO la suelta cuando la extensión la consume.
    if (CMSimpleQueueEnqueue(gQueue, sample) != noErr) CFRelease(sample);
    return true;
}

int MatteStudioCamera_Clients(void)
{
    if (gSource == 0) return -1;
    CMIOObjectPropertyAddress address = Address(ClientsSelector);
    CFStringRef value = NULL;
    UInt32 used = 0;
    if (CMIOObjectGetPropertyData(gSource, &address, 0, NULL, sizeof(value), &used, &value) != noErr || value == NULL)
        return -1;
    int clients = CFStringGetIntValue(value);
    CFRelease(value);
    return clients;
}

void MatteStudioCamera_Close(void)
{
    if (gDevice != 0 && gSink != 0 && gQueue != NULL) CMIODeviceStopStream(gDevice, gSink);
    if (gQueue != NULL) CFRelease(gQueue);
    if (gPool != NULL) CVPixelBufferPoolRelease(gPool);
    if (gFormat != NULL) CFRelease(gFormat);
    gQueue = NULL;
    gPool = NULL;
    gFormat = NULL;
    gDevice = gSink = gSource = 0;
    gWidth = gHeight = 0;
}
