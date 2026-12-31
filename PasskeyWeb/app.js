import express from "express";
import fs from "node:fs";
import https from "node:https";
import path from "node:path";
import config from "config";

const app = express();

// Pug
app.set("view engine", "pug");
app.set("views", path.join(process.cwd(), "views"));

// SimpleWebAuthn
app.use(
  "/vendor",
  express.static(
    path.join(process.cwd(), "node_modules/@simplewebauthn/browser/dist"),
  ),
);

// Static files
app.use(express.static(path.join(process.cwd(), "public")));

// Routes
app.get("/", (req, res) => {
  res.render("index", {
    defaultUser: config.get("DefaultUser"),
    apiBaseUrl: config.get("ApiBaseUrl"),
  });
});

const tlsOptions = {
  key: fs.readFileSync(path.join(process.cwd(), config.get("Ssl").KeyPath)),
  cert: fs.readFileSync(path.join(process.cwd(), config.get("Ssl").Path)),
};
const url = new URL(config.get("Url"));
const PORT = Number(url.port || (url.protocol === "https:" ? 443 : 80));
https.createServer(tlsOptions, app).listen(PORT, () => {
  console.log(url.href);
});
