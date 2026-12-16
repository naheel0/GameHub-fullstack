import { ImageResponse } from "next/og";

export const alt = "GameHub — the whole catalog, live";
export const size = { width: 1200, height: 630 };
export const contentType = "image/png";

/** Social card for the storefront, generated at request time. The next/og
 *  `opengraph-image` convention wires the og:image tag automatically, so there
 *  is no static asset to keep in sync with the catalogue. */
export default function Image() {
  return new ImageResponse(
    (
      <div
        style={{
          width: "100%",
          height: "100%",
          // Satori defaults to content-box; height:100% plus padding would
          // overflow the 630px canvas and push the footer off the card.
          boxSizing: "border-box",
          display: "flex",
          flexDirection: "column",
          background: "#0d0d10",
          backgroundImage:
            "radial-gradient(ellipse 70% 50% at 15% 0%, rgba(255,45,85,0.22) 0, transparent 60%), radial-gradient(ellipse 70% 50% at 85% 100%, rgba(62,230,240,0.12) 0, transparent 60%)",
          padding: "52px 68px",
          fontFamily: "sans-serif",
        }}
      >
        {/* the mark echoed: three leaning bars, accent → ink → ghost */}
        <div style={{ display: "flex", gap: 6 }}>
          <div style={{ width: 24, height: 14, background: "#ff2d55", transform: "skewX(-26deg)", display: "flex" }} />
          <div style={{ width: 24, height: 14, background: "#f4f1f2", transform: "skewX(-26deg)", display: "flex" }} />
          <div style={{ width: 24, height: 14, background: "#3a3a44", transform: "skewX(-26deg)", display: "flex" }} />
        </div>

        {/* grows to fill the middle so the footer always stays on the canvas */}
        <div style={{ display: "flex", flexDirection: "column", justifyContent: "center", flexGrow: 1 }}>
          <div style={{ fontSize: 64, color: "#f4f1f2", lineHeight: 1, fontWeight: 800, letterSpacing: -1, display: "flex" }}>
            GAMEHUB
          </div>
          <div style={{ fontSize: 25, color: "#ff2d55", letterSpacing: 3, marginTop: 14, display: "flex" }}>
            THE WHOLE CATALOG, LIVE
          </div>
          <div style={{ fontSize: 20, color: "#94909c", lineHeight: 1.45, marginTop: 16, display: "flex" }}>
            Every title, rating and price in rupees — search, compare and find your next game.
          </div>
        </div>

        <div
          style={{
            display: "flex",
            justifyContent: "space-between",
            alignItems: "center",
            fontSize: 18,
            color: "#94909c",
            borderTop: "1px solid rgba(255,255,255,0.12)",
            paddingTop: 18,
            letterSpacing: 2,
          }}
        >
          <span style={{ color: "#3ee6f0" }}>GAMEHUB.NAHEEL.ME</span>
          <span>BUILT BY NAHEEL</span>
        </div>
      </div>
    ),
    { ...size },
  );
}
