import syncroPreset from "@syncro/ui/tailwind-preset";

/** @type {import('tailwindcss').Config} */
export default {
  presets: [syncroPreset],
  content: [
    "./index.html",
    "./src/**/*.{js,ts,jsx,tsx}",
    "../../packages/ui/src/**/*.{js,ts,jsx,tsx}",
  ],
};
