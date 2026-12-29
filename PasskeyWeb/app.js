import express from "express";
import path from "node:path";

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
  res.render("index");
});

app.listen(3000, "localhost", () => console.log("http://localhost:3000"));
