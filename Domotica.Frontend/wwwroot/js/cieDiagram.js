// Pinta el diagrama de cromaticidad CIE 1931 en un canvas píxel a píxel.
// Cada píxel representa la coordenada CIE (x, y) correspondiente,
// con x e y en el rango [0, 1] cubriendo todo el canvas.

window.ciePaintDiagram = function (canvasId) {
    const canvas = document.getElementById(canvasId);
    if (!canvas) return;
    const ctx = canvas.getContext("2d");
    const W = canvas.width;
    const H = canvas.height;

    const imageData = ctx.createImageData(W, H);
    const data = imageData.data;

    // El canvas cubre x:[0,1], y:[0,1]
    const xMin = 0.0, xMax = 1.0;
    const yMin = 0.0, yMax = 1.0;

    // Conversión xyY → XYZ → sRGB
    function xyyToSrgb(x, y) {
        const Y = 1.0;
        if (y < 0.0001) return null;
        const X = (Y / y) * x;
        const Z = (Y / y) * (1.0 - x - y);

        // XYZ → sRGB lineal (D65)
        let r =  3.2404542 * X - 1.5371385 * Y - 0.4985314 * Z;
        let g = -0.9692660 * X + 1.8760108 * Y + 0.0415560 * Z;
        let b =  0.0556434 * X - 0.2040259 * Y + 1.0572252 * Z;

        // Normalizar al máximo para evitar clipping (preservar cromaticidad)
        const maxC = Math.max(r, g, b);
        if (maxC > 1.0) { r /= maxC; g /= maxC; b /= maxC; }

        r = Math.max(0, r);
        g = Math.max(0, g);
        b = Math.max(0, b);

        // Gamma sRGB
        const gamma = c => c <= 0.0031308 ? 12.92 * c : 1.055 * Math.pow(c, 1 / 2.4) - 0.055;

        return [
            Math.round(gamma(r) * 255),
            Math.round(gamma(g) * 255),
            Math.round(gamma(b) * 255)
        ];
    }

    for (let py = 0; py < H; py++) {
        for (let px = 0; px < W; px++) {
            // Mapear píxel a coordenadas CIE x,y
            const cx = xMin + (px / W) * (xMax - xMin);
            const cy = yMax - (py / H) * (yMax - yMin); // y invertida (arriba=máximo)

            const idx = (py * W + px) * 4;

            // Pintar siempre el color correspondiente a (cx, cy)
            const rgb = xyyToSrgb(cx, cy);
            if (rgb) {
                data[idx]     = rgb[0];
                data[idx + 1] = rgb[1];
                data[idx + 2] = rgb[2];
                data[idx + 3] = 255;
            } else {
                // y ≈ 0: negro
                data[idx]     = 0;
                data[idx + 1] = 0;
                data[idx + 2] = 0;
                data[idx + 3] = 255;
            }
        }
    }

    ctx.putImageData(imageData, 0, 0);
};

// Devuelve posición relativa del puntero dentro del canvas
window.cieDiagramGetOffset = function (el, clientX, clientY) {
    const rect = el.getBoundingClientRect();
    return {
        x: clientX - rect.left,
        y: clientY - rect.top,
        w: rect.width,
        h: rect.height
    };
};
