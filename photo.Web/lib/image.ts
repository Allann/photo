export function getImageSrc(blobId: string): string {
  return `${process.env.NEXT_PUBLIC_BLOB_URL}/${blobId}`
}
