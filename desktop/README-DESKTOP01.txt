PRISMA PSYCHO CAM / DESKTOP06-R14 · Windows x64
===========================================
Extraer la carpeta completa, ejecutar PRISMA.exe. No requiere flashear el ESP32.
Compatible con Estable Debug 2 y LAN02-R2; configurar Wi-Fi desde Web Admin. Cerrar el navegador PSYCHO para no duplicar el stream.
1. Ingresar IP o nombre mostrado en el LCD (p.ej. psycho-aabbcc.local). CONECTAR. La app añade puerto 81 /stream. Nombre corto añade .local. Si se corta el MJPEG, reintenta automáticamente (1, 2, 4, 8 s) conservando la última imagen y la sesión neuronal. DESCONECTAR cancela los reintentos. Si Windows no resuelve mDNS, usar IP. PC y appliance deben estar en una red alcanzable.
2. Pulsar DIAGNÓSTICO o F2. El panel se actualiza una vez por segundo.
3. Seleccionar Eyeballs, 128 px, Auto (GPU/CPU), 3 inferencias/s, Mix 100.
4. INICIAR DNET. Ver WAIT_FRAME / LOAD_MODEL / PREPROCESS / RUN / OUTPUT / ERROR.
   Auto intenta DirectML; ante error explícito intenta CPU y conserva el error original.
   DirectML y CPU explícitos sirven para comparar. Una sesión DML puede usar CPU por operador.
   Si queda en RUN, enviar captura con el tiempo de etapa; no se promete timeout/cancelación de un Run nativo.
5. Si funciona, subir el límite a 30 y comparar 96, 128, 160 y 192 px.
6. F11 pantalla completa, Escape vuelve. F2 abre diagnóstico fuera de fullscreen.
7. COPIAR copia estado y eventos; EXPORTAR LOG guarda JSON de sesión.

RX: JPEG recibidos; INFERENCE: ejecuciones terminadas; PAINT: eventos de dibujo, no refresh físico.
OUT applied: salidas aplicadas al visor. Delta RGB: diferencia media entre entrada original y salida neuronal.
Run: duración de ejecución ORT con copia de salida. Total incluye preparación; no es tiempo GPU puro.
Local latency: tiempo desde llegada JPEG a resultado (no latencia sensor-a-pantalla).
CPU y RAM son del proceso; no se mide aún GPU utilization ni timestamps GPU.
Modelos originales convertidos a ONNX en CI, sin reentrenar; conservar DLLs y carpeta models.
Presentación inicial GDI+, host WinForms, DLLs administradas y ORT nativo. No incluye animación STATIC2,
render D3D11, ABI C, multi-appliance, ni Composition workspace: permanecen pendientes.

R14: Estabilidad temporal % (0 por defecto). Comparar 0 y 35 con DNET nativo 256, Scale Lock desactivado, misma escena y feedback. F2 muestra movimiento RGB medio, peso efectivo y costo CPU. El historial se descarta al cambiar parámetros o tras pausas mayores a 1.5 s. No compensa desplazamientos espaciales; movimientos locales pueden producir estelas. No altera el feedback neuronal.
