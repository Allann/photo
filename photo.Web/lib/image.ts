/** Images are served through the web app's /img proxy, which forwards the Member's token to the API. */
export function getImageSrc(blobId: string): string {
  return `/img/${blobId}`
}
