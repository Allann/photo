import type { NextRequest } from "next/server"
import { handlers } from "@/lib/auth"
import { withRequestHost } from "@/lib/request-host"

export const GET = (req: NextRequest) => handlers.GET(withRequestHost(req))
export const POST = (req: NextRequest) => handlers.POST(withRequestHost(req))
