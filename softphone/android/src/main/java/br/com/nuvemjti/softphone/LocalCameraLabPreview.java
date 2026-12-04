package br.com.nuvemjti.softphone;

import android.annotation.SuppressLint;
import android.content.Context;
import android.graphics.Matrix;
import android.graphics.SurfaceTexture;
import android.hardware.camera2.CameraAccessException;
import android.hardware.camera2.CameraCaptureSession;
import android.hardware.camera2.CameraCharacteristics;
import android.hardware.camera2.CameraDevice;
import android.hardware.camera2.CameraManager;
import android.hardware.camera2.CaptureRequest;
import android.hardware.camera2.params.StreamConfigurationMap;
import android.os.Handler;
import android.os.Looper;
import android.util.Size;
import android.view.Surface;
import android.view.TextureView;
import android.widget.Toast;

import java.util.Arrays;
import java.util.Collections;
import java.util.Comparator;
import java.util.function.Consumer;

/**
 * Diagnostic-only preview with a single Camera2 target. No encoder or SIP video renderer.
 */
final class LocalCameraLabPreview extends TextureView implements TextureView.SurfaceTextureListener {
    private final Handler main = new Handler(Looper.getMainLooper());
    private final Consumer<String> diagnostic;
    private boolean requested;
    private int generation;
    private boolean firstFrame;
    private CameraDevice device;
    private CameraCaptureSession session;
    private Surface output;
    private Size captureSize;
    private int sensorOrientation;
    private final Runnable frameTimeout = () -> {
        if (requested && !firstFrame) fail("Camera2 local: nenhum quadro exibido em 6 segundos.");
    };

    LocalCameraLabPreview(Context context, Consumer<String> diagnostic) {
        super(context);
        this.diagnostic = diagnostic;
        setContentDescription("Prévia da câmera local");
        setSurfaceTextureListener(this);
    }

    void start() {
        requested = true;
        firstFrame = false;
        main.postDelayed(frameTimeout, 6000);
        if (isAvailable()) open(getSurfaceTexture());
    }

    void stop() {
        requested = false;
        main.removeCallbacks(frameTimeout);
        closeCapture();
    }

    private void closeCapture() {
        generation++;
        if (session != null) session.close();
        if (device != null) device.close();
        if (output != null) output.release();
        session = null;
        device = null;
        output = null;
        captureSize = null;
    }

    @SuppressLint("MissingPermission") // PhoneActivity checks or requests CAMERA before starting.
    private void open(SurfaceTexture texture) {
        int opening = ++generation;
        CameraManager cameras = getContext().getSystemService(CameraManager.class);
        try {
            if (cameras == null) throw new IllegalStateException("Serviço de câmera indisponível");
            for (String id : cameras.getCameraIdList()) {
                CameraCharacteristics info = cameras.getCameraCharacteristics(id);
                if (!Integer.valueOf(CameraCharacteristics.LENS_FACING_FRONT)
                        .equals(info.get(CameraCharacteristics.LENS_FACING))) continue;
                StreamConfigurationMap config = info.get(CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP);
                Size[] sizes = config == null ? null : config.getOutputSizes(SurfaceTexture.class);
                if (sizes == null || sizes.length == 0) continue;
                captureSize = Arrays.stream(sizes).min(Comparator.comparingInt(size ->
                    Math.abs(size.getWidth() - 640) + Math.abs(size.getHeight() - 480))).get();
                Integer orientation = info.get(CameraCharacteristics.SENSOR_ORIENTATION);
                sensorOrientation = orientation == null ? 0 : orientation;
                texture.setDefaultBufferSize(captureSize.getWidth(), captureSize.getHeight());
                fitPreview();
                diagnostic.accept("Camera2 local: abrindo câmera frontal em " + captureSize + ".");
                cameras.openCamera(id, new CameraDevice.StateCallback() {
                    @Override public void onOpened(CameraDevice opened) {
                        if (opening != generation) {
                            opened.close();
                            return;
                        }
                        device = opened;
                        configure(opened, texture, opening);
                    }

                    @Override public void onDisconnected(CameraDevice camera) {
                        camera.close();
                        if (opening == generation) fail("Camera2 local: câmera desconectada.");
                    }

                    @Override public void onError(CameraDevice camera, int error) {
                        camera.close();
                        if (opening == generation) fail("Camera2 local: erro ao abrir (" + error + ").");
                    }
                }, main);
                return;
            }
            fail("Camera2 local: câmera frontal indisponível.");
        } catch (CameraAccessException error) {
            fail("Camera2 local: acesso falhou (" + error.getReason() + ").");
        } catch (RuntimeException error) {
            fail("Camera2 local: abertura falhou (" + error.getClass().getSimpleName() + ").");
        }
    }

    @SuppressWarnings("deprecation") // Use the same session API on all supported Android versions.
    private void configure(CameraDevice camera, SurfaceTexture texture, int opening) {
        try {
            output = new Surface(texture);
            CaptureRequest.Builder request = camera.createCaptureRequest(CameraDevice.TEMPLATE_PREVIEW);
            request.addTarget(output);
            camera.createCaptureSession(Collections.singletonList(output), new CameraCaptureSession.StateCallback() {
                @Override public void onConfigured(CameraCaptureSession configured) {
                    if (opening != generation) {
                        configured.close();
                        return;
                    }
                    session = configured;
                    try {
                        session.setRepeatingRequest(request.build(), null, main);
                        diagnostic.accept("Camera2 local: sessão ativa com uma saída.");
                    } catch (CameraAccessException | RuntimeException error) {
                        fail("Camera2 local: falha ao iniciar captura (" + error.getClass().getSimpleName() + ").");
                    }
                }

                @Override public void onConfigureFailed(CameraCaptureSession failed) {
                    failed.close();
                    if (opening == generation) fail("Camera2 local: falha ao configurar a saída única.");
                }
            }, main);
        } catch (CameraAccessException | RuntimeException error) {
            fail("Camera2 local: falha ao criar sessão (" + error.getClass().getSimpleName() + ").");
        }
    }

    private void fail(String event) {
        stop();
        diagnostic.accept(event);
        Toast.makeText(getContext(), event, Toast.LENGTH_LONG).show();
    }

    private void fitPreview() {
        if (captureSize == null || getDisplay() == null || getWidth() == 0 || getHeight() == 0) return;
        int rotation = getDisplay().getRotation() * 90;
        boolean swap = (sensorOrientation - rotation + 360) % 180 != 0;
        int width = swap ? captureSize.getHeight() : captureSize.getWidth();
        int height = swap ? captureSize.getWidth() : captureSize.getHeight();
        float scale = Math.min((float) getWidth() / width, (float) getHeight() / height);
        Matrix transform = new Matrix();
        float scaleX = width * scale / getWidth();
        float scaleY = height * scale / getHeight();
        if (rotation % 180 != 0) {
            scaleX = height * scale / getWidth();
            scaleY = width * scale / getHeight();
        }
        transform.setScale(scaleX, scaleY, getWidth() / 2f, getHeight() / 2f);
        transform.postRotate(-rotation, getWidth() / 2f, getHeight() / 2f);
        setTransform(transform);
    }

    @Override public void onSurfaceTextureAvailable(SurfaceTexture texture, int width, int height) {
        if (requested) open(texture);
    }

    @Override public void onSurfaceTextureSizeChanged(SurfaceTexture texture, int width, int height) {
        fitPreview();
    }

    @Override public boolean onSurfaceTextureDestroyed(SurfaceTexture texture) {
        closeCapture();
        return true;
    }

    @Override public void onSurfaceTextureUpdated(SurfaceTexture texture) {
        if (requested && session != null && !firstFrame) {
            firstFrame = true;
            main.removeCallbacks(frameTimeout);
            diagnostic.accept("Camera2 local: primeiro quadro exibido durante a chamada.");
        }
    }
}
