/** Marketing imagery (professional property photography served by the Unsplash CDN). Swap for your own CDN assets in production. */
const u = (id: string) => `https://images.unsplash.com/photo-${id}?auto=format&fit=crop&w=1200&q=70`;

export const HERO_IMAGE = u('1600596542815-ffad4c1539a9');
export const ABOUT_IMAGE = u('1600585154340-be6161a56a0c');
export const CTA_IMAGE = u('1613490493576-7fde63acd811');

export const CATEGORY_IMAGES = {
  apartment: u('1545324418-cc1a3fa10c00'),
  villa: u('1613490493576-7fde63acd811'),
  commercial: u('1486406146926-c627a92ad1ab'),
  plot: u('1500382017468-9049fed747ef'),
};
