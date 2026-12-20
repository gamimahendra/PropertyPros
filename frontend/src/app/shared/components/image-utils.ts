const ALLOWED = ['image/jpeg', 'image/png', 'image/webp'];
const MAX_INPUT_BYTES = 15 * 1024 * 1024;

/**
 * Reads an image picked by the user, validates type/size, downsizes it on a canvas and returns a JPEG data URL.
 * Keeps uploads small before they are sent to the API (no third-party library).
 */
export async function readImageAsDataUrl(file: File, maxSize = 1280, quality = 0.78): Promise<string> {
  if (!ALLOWED.includes(file.type)) throw new Error(`${file.name}: only JPG, PNG or WebP images are allowed.`);
  if (file.size > MAX_INPUT_BYTES) throw new Error(`${file.name}: image is larger than 15 MB.`);
  const url = URL.createObjectURL(file);
  try {
    const img = await new Promise<HTMLImageElement>((resolve, reject) => {
      const el = new Image();
      el.onload = () => resolve(el);
      el.onerror = () => reject(new Error(`${file.name}: the file could not be read as an image.`));
      el.src = url;
    });
    const scale = Math.min(1, maxSize / Math.max(img.naturalWidth, img.naturalHeight));
    const w = Math.max(1, Math.round(img.naturalWidth * scale)), h = Math.max(1, Math.round(img.naturalHeight * scale));
    const canvas = document.createElement('canvas');
    canvas.width = w;
    canvas.height = h;
    const ctx = canvas.getContext('2d');
    if (!ctx) throw new Error('Your browser cannot process images.');
    ctx.fillStyle = '#fff';
    ctx.fillRect(0, 0, w, h);
    ctx.drawImage(img, 0, 0, w, h);
    return canvas.toDataURL('image/jpeg', quality);
  } finally {
    URL.revokeObjectURL(url);
  }
}
