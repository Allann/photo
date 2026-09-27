import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  // The Aspire dashboard links the web as web-photo.dev.localhost:3000; without this, `next dev`
  // blocks its dev resources (HMR) for that host.
  allowedDevOrigins: ["*.dev.localhost"],
  experimental: {
    serverActions: {
      // Sharing a photo sends the JPG through a Server Action; the API accepts up to 25 MB.
      bodySizeLimit: "26mb",
    },
  },
  // Browser-side API calls go through the web origin, so the API needs no CORS policy.
  async rewrites() {
    return [
      {
        source: "/backend/:path*",
        destination: `${process.env.API_URL ?? "http://localhost:5000"}/:path*`,
      },
    ];
  },
};

export default nextConfig;
