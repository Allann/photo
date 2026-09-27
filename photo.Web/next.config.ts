import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  experimental: {
    serverActions: {
      // Sharing a photo sends the JPG through a Server Action; the API accepts up to 25 MB.
      bodySizeLimit: "26mb",
    },
  },
};

export default nextConfig;
