import { redirect } from "next/navigation"

// Sharing a photo now creates a Work in the Studio; Posting to a Group is a separate step.
export default function UploadPage() {
  redirect("/studio/share")
}
