/**
 * Images are served through the web app's /img proxy, which forwards the Member's token to the API.
 * Pass `gallery` for images shown in a Member Gallery: signed-in Members then get full resolution,
 * and guests of a Paid Tier Member get medium.
 */
export function getImageSrc(blobId: string, options: { gallery?: boolean } = {}): string {
  return options.gallery ? `/img/${blobId}?context=gallery` : `/img/${blobId}`
}
