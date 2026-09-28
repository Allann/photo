const MAX_BYTES = 25 * 1024 * 1024

/** Client-side check matching the API's Image Ingest rules: JPEG only, under 25 MB. Returns an error message or null. */
export function photoFileError(file: File): string | null {
  if (file.type !== "image/jpeg") return "Only JPEG files are accepted."
  if (file.size > MAX_BYTES) return "File must be under 25 MB."
  return null
}
