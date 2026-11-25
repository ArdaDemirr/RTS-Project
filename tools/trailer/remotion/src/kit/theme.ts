import { loadFont as loadCinzel } from "@remotion/google-fonts/Cinzel";
import { loadFont as loadCinzelDecorative } from "@remotion/google-fonts/CinzelDecorative";
import { loadFont as loadInter } from "@remotion/google-fonts/Inter";

const cinzel = loadCinzel("normal", { weights: ["600", "800"], subsets: ["latin"] });
const decorative = loadCinzelDecorative("normal", { weights: ["700", "900"], subsets: ["latin"] });
const inter = loadInter("normal", { weights: ["400", "600"], subsets: ["latin"] });

export const FONT = {
  title: cinzel.fontFamily,
  logo: decorative.fontFamily,
  body: inter.fontFamily,
};

export const COLOR = {
  charcoal: "#0b0a0c",
  charcoal2: "#17130f",
  ember: "#ff6a1f",
  emberHot: "#ffb347",
  gold: "#f3c969",
  goldDeep: "#b9852c",
  cream: "#fff3d6",
  teal: "#0f4c5c",
};

export const GOLD_GRADIENT =
  "linear-gradient(180deg, #fff3d6 0%, #f3c969 38%, #ff9a3c 70%, #b9482a 100%)";

export const easeOut = [0.16, 1, 0.3, 1] as const;
