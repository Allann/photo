import type { ExifData } from "@/lib/types"

interface Props {
  exif: ExifData
}

export function ExifDisplay({ exif }: Props) {
  const pills = [
    exif.shutterSpeed != null && `${exif.shutterSpeed}s`,
    exif.aperture != null && `f/${exif.aperture}`,
    exif.iso != null && `ISO ${exif.iso}`,
    exif.focalLength != null && `${exif.focalLength}mm`,
    exif.make != null && `${exif.make}${exif.model != null ? ` ${exif.model}` : ""}`,
  ].filter((v): v is string => typeof v === "string")

  if (pills.length === 0) return null

  return (
    <div className="flex flex-wrap gap-1">
      {pills.map(pill => (
        <span key={pill} className="text-xs bg-black/70 text-zinc-200 px-2 py-0.5 rounded-full">
          {pill}
        </span>
      ))}
    </div>
  )
}
