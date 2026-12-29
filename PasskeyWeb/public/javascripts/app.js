const { apiBaseUrl } = window.appConfig;
const $ = (id) => document.getElementById(id);

// --------------------------------------------------
// UI helpers
// --------------------------------------------------
const show = (id) => {
  for (const x of ["login", "dashboard", "prompt"]) {
    $(x).classList.toggle("hidden", x !== id);
  }

  $("message").textContent = "";
};
async function run(fn) {
  try {
    await fn();
  } catch (e) {
    console.error(e);
    $("message").textContent = e.message || String(e);
  }
}

// --------------------------------------------------
// API helper
// --------------------------------------------------
async function request(route, body, method) {
  const res = await fetch(apiBaseUrl + route, {
    method: method || (body === undefined ? "GET" : "POST"),
    credentials: "include",
    headers: {
      "Content-Type": "application/json",
    },
    ...(body === undefined
      ? {}
      : {
          body: JSON.stringify(body),
        }),
  });
  const text = await res.text();
  let data = null;
  if (text) {
    try {
      data = JSON.parse(text);
    } catch {
      if (res.ok) {
        throw new Error("Invalid JSON response from API");
      }
    }
  }
  if (!res.ok) {
    throw new Error(
      data?.error ||
        (res.status === 401
          ? "Invalid credentials or session expired"
          : `Request failed (${res.status})`),
    );
  }
  return data;
}

// --------------------------------------------------
// Dashboard
// --------------------------------------------------
async function dashboard(promptForPasskey = true) {
  const me = await request("/api/me");
  const keys = await request("/api/passkeys");
  $("greeting").textContent = `Hello, ${me.username}!`;
  const container = $("keys");
  container.replaceChildren();
  if (keys.length) {
    $("enrol").textContent = "Add another passkey";
  } else {
    const p = document.createElement("p");
    p.textContent = "No passkeys registered.";
    container.append(p);
    $("enrol").textContent = "Add a passkey";
  }
  keys.forEach((key, i) => {
    const row = document.createElement("div");
    row.className = "key";

    // Display name
    const label = document.createElement("span");

    label.textContent = key.name || `Passkey ${i + 1}`;

    // Rename button
    const rename = document.createElement("button");
    rename.type = "button";
    rename.className = "secondary";
    rename.textContent = "Rename";
    rename.addEventListener("click", () =>
      run(async () => {
        const name = window.prompt(
          "Enter a name for this passkey:",
          key.name || "",
        );
        if (name === null) return;
        const trimmed = name.trim();
        if (!trimmed || trimmed.length > 100) {
          throw new Error("Name must contain 1-100 characters");
        }
        await request(
          "/api/passkeys/" + encodeURIComponent(key.id) + "/name",
          {
            name: trimmed,
          },
          "PUT",
        );
        await dashboard(false);
      }),
    );

    // Remove button
    const remove = document.createElement("button");
    remove.type = "button";
    remove.className = "danger";
    remove.textContent = "Remove";
    remove.addEventListener("click", () =>
      run(async () => {
        if (!window.confirm(`Remove ${label.textContent}?`)) {
          return;
        }
        await request(
          "/api/passkeys/" + encodeURIComponent(key.id),
          undefined,
          "DELETE",
        );
        await dashboard(false);
      }),
    );
    row.append(label, rename, remove);
    container.append(row);
  });
  show(promptForPasskey && !keys.length ? "prompt" : "dashboard");
}

// --------------------------------------------------
// Username/password login
// --------------------------------------------------
$("loginForm").addEventListener("submit", (e) => {
  e.preventDefault();
  run(async () => {
    await request("/api/login", {
      username: $("username").value,
      password: $("password").value,
    });
    await dashboard();
  });
});

// --------------------------------------------------
// Passkey login
// --------------------------------------------------
$("passkeyLogin").addEventListener("click", () =>
  run(async () => {
    const options = await request("/api/passkeys/login/options", {});
    const credential = await navigator.credentials.get({
      publicKey: PublicKeyCredential.parseRequestOptionsFromJSON(options)
    });
    await request("/api/passkeys/login/verify", credential.toJSON());
    await dashboard(false);
  }),
);

// --------------------------------------------------
// Register passkey
// --------------------------------------------------
async function enrol() {
  // Step 1: Get registration options
  const options = await request("/api/passkeys/register/options", {});

  // Step 2: Create passkey using browser/authenticator
  const credential = await navigator.credentials.create({
    publicKey: PublicKeyCredential.parseCreationOptionsFromJSON(options)
  });

  // Step 3: Verify and save passkey
  const result = await request(
    "/api/passkeys/register/verify",
    credential.toJSON(),
  );

  // Step 4: Refresh dashboard
  await dashboard(false);

  // Step 5: Ask for a friendly name
  const name = window.prompt(
    "Give this passkey a name:\n\n" +
      "Examples:\n" +
      "• iPhone - iCloud Keychain\n" +
      "• Laptop - Windows Hello\n" +
      "• YubiKey USB",
    "",
  );
  if (name === null || !name.trim()) {
    return;
  }
  const trimmed = name.trim();
  if (trimmed.length > 100) {
    throw new Error("Name must contain 1-100 characters");
  }

  // Step 6: Update passkey display name
  await request(
    "/api/passkeys/" + encodeURIComponent(result.id) + "/name",
    {
      name: trimmed,
    },
    "PUT",
  );

  // Step 7: Refresh dashboard with new name
  await dashboard(false);
}

// --------------------------------------------------
// Create / Add passkey
// --------------------------------------------------
$("create").addEventListener("click", () => run(enrol));
$("enrol").addEventListener("click", () => run(enrol));

// --------------------------------------------------
// Skip passkey registration
// --------------------------------------------------
$("skip").addEventListener("click", () => {
  show("dashboard");
});

// --------------------------------------------------
// Logout
// --------------------------------------------------
$("logout").addEventListener("click", () =>
  run(async () => {
    await request("/api/logout", {});
    show("login");
  }),
);

// --------------------------------------------------
// Initialise application
// --------------------------------------------------
run(async () => {
  try {
    await dashboard(false);
  } catch {
    show("login");
  }
});
