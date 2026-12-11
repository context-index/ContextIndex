// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
// Passkeys (WebAuthn) of ContextIndex (docs/SECURITY.md, "Passkeys"); ES module, no dependencies, works offline.
// The server (ASP.NET Core Identity) creates the options and verifies every response; this module only passes them to the browser's
// navigator.credentials and back. Buttons work through document-level handlers, so they work on static sign-in pages and in the interactive
// profile alike:
//   [data-ci-passkey-sign-in]       sign in without a user name or password (data-return-url)
//   [data-ci-passkey-second-factor] the passkey as second factor (data-return-url, data-remember-field)
//   [data-ci-passkey-register]      add a passkey on a static page (data-name-field, data-password-field, data-done-url)
// Every button names an element (data-error-target) whose data-cancelled / data-failed / data-unsupported texts are shown on failure.
// Blazor calls window.ci.passkeys.register(token, name) and window.ci.passkeys.reauthenticate() and gets { ok, ... } back.

const HEADERS = { "Content-Type": "application/json", "X-Requested-With": "ContextIndex" };

function supported() {
    return typeof window.PublicKeyCredential === "function" && !!navigator.credentials && window.isSecureContext;
}

function toBase64Url(buffer) {
    const bytes = new Uint8Array(buffer);
    let text = "";
    for (const b of bytes) text += String.fromCharCode(b);
    return btoa(text).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

function fromBase64Url(value) {
    const base64 = value.replace(/-/g, "+").replace(/_/g, "/") + "===".slice((value.length + 3) % 4);
    const text = atob(base64);
    const bytes = new Uint8Array(text.length);
    for (let i = 0; i < text.length; i++) bytes[i] = text.charCodeAt(i);
    return bytes.buffer;
}

// The options JSON of the server as WebAuthn options (the browser's parser where it exists, else by hand).
function creationOptions(json) {
    if (typeof PublicKeyCredential.parseCreationOptionsFromJSON === "function") return PublicKeyCredential.parseCreationOptionsFromJSON(json);
    const options = { ...json, challenge: fromBase64Url(json.challenge), user: { ...json.user, id: fromBase64Url(json.user.id) } };
    if (json.excludeCredentials) options.excludeCredentials = json.excludeCredentials.map(c => ({ ...c, id: fromBase64Url(c.id) }));
    return options;
}

function requestOptions(json) {
    if (typeof PublicKeyCredential.parseRequestOptionsFromJSON === "function") return PublicKeyCredential.parseRequestOptionsFromJSON(json);
    const options = { ...json, challenge: fromBase64Url(json.challenge) };
    if (json.allowCredentials) options.allowCredentials = json.allowCredentials.map(c => ({ ...c, id: fromBase64Url(c.id) }));
    return options;
}

// The credential as JSON for the server (toJSON where it exists, else by hand).
function credentialJson(credential) {
    if (typeof credential.toJSON === "function") return credential.toJSON();
    const response = credential.response;
    const json = {
        id: credential.id, rawId: toBase64Url(credential.rawId), type: credential.type,
        clientExtensionResults: credential.getClientExtensionResults ? credential.getClientExtensionResults() : {},
        authenticatorAttachment: credential.authenticatorAttachment ?? undefined,
        response: { clientDataJSON: toBase64Url(response.clientDataJSON) },
    };
    if (response.attestationObject) {
        json.response.attestationObject = toBase64Url(response.attestationObject);
        json.response.transports = response.getTransports ? response.getTransports() : [];
    } else {
        json.response.authenticatorData = toBase64Url(response.authenticatorData);
        json.response.signature = toBase64Url(response.signature);
        json.response.userHandle = response.userHandle ? toBase64Url(response.userHandle) : null;
    }
    return json;
}

async function post(url, body) {
    const response = await fetch(url, { method: "POST", headers: HEADERS, credentials: "same-origin", body: JSON.stringify(body ?? {}) });
    let data = null;
    try { data = await response.json(); } catch { data = null; }
    return { ok: response.ok, status: response.status, data };
}

// Runs a ceremony: options from the server, the browser's prompt, the response to the server. Returns { ok, data } or { ok: false, error }.
async function ceremony(optionsUrl, optionsBody, responseUrl, responseBody, create) {
    if (!supported()) return { ok: false, error: "unsupported" };
    const options = await post(optionsUrl, optionsBody);
    if (!options.ok) return { ok: false, error: options.data?.error ?? "failed", message: options.data?.message };
    const json = create ? options.data.options : options.data;
    let credential;
    try {
        credential = create
            ? await navigator.credentials.create({ publicKey: creationOptions(json) })
            : await navigator.credentials.get({ publicKey: requestOptions(json) });
    } catch (error) {
        return { ok: false, error: error?.name === "NotAllowedError" || error?.name === "AbortError" ? "cancelled" : "failed" };
    }
    if (!credential) return { ok: false, error: "cancelled" };
    const result = await post(responseUrl, { ...responseBody(options.data), credential: credentialJson(credential) });
    if (!result.ok) return { ok: false, error: result.data?.error ?? "failed", message: result.data?.message };
    return { ok: true, data: result.data };
}

function showError(button, result) {
    const target = button.dataset.errorTarget ? document.getElementById(button.dataset.errorTarget) : null;
    if (!target) return;
    const text = result.message
        || (result.error === "cancelled" ? target.dataset.cancelled
            : result.error === "unsupported" ? target.dataset.unsupported
            : result.error === "proof" ? (target.dataset.proof || target.dataset.failed)
            : target.dataset.failed);
    target.textContent = text || "";
    target.hidden = !text;
}

async function run(button, action) {
    if (button.dataset.busy === "true") return;
    button.dataset.busy = "true";
    button.setAttribute("aria-busy", "true");
    const target = button.dataset.errorTarget ? document.getElementById(button.dataset.errorTarget) : null;
    if (target) target.hidden = true;
    try {
        const result = await action();
        if (result.ok) {
            const redirect = result.data?.redirect ?? button.dataset.doneUrl;
            if (redirect) window.location.assign(redirect);
            return;
        }
        if (result.data?.redirect) { window.location.assign(result.data.redirect); return; }
        showError(button, result);
    } catch {
        showError(button, { ok: false, error: "failed" });
    } finally {
        button.dataset.busy = "false";
        button.removeAttribute("aria-busy");
    }
}

function field(id) {
    const element = id ? document.getElementById(id) : null;
    return element ? element.value : undefined;
}

const passkeys = {
    supported,

    /** Sign-in without a user name (discoverable passkeys). */
    signIn(returnUrl) {
        return ceremony("/account/passkeys/sign-in/options", {}, "/account/passkeys/sign-in", () => ({ returnUrl }), false);
    },

    /** The passkey as second factor of a pending sign-in. */
    secondFactor(remember) {
        return ceremony("/account/passkeys/two-factor/options", {}, "/account/passkeys/two-factor", () => ({ remember: !!remember }), false);
    },

    /** Adds a passkey to the signed-in account; token: a confirmation of identity (or null shortly after the sign-in). */
    register(token, name, password) {
        return ceremony("/account/passkeys/register/options", { token: token ?? null, password: password ?? null }, "/account/passkeys/register",
            options => ({ name: name ?? "", token: options.token ?? token ?? null }), true);
    },

    /** Confirms the identity of the signed-in user with a passkey; { ok, data: { token, validUntil } }. */
    reauthenticate() {
        return ceremony("/account/passkeys/reauthenticate/options", {}, "/account/passkeys/reauthenticate", () => ({}), false);
    },
};

document.addEventListener("click", event => {
    const button = event.target instanceof Element ? event.target.closest("[data-ci-passkey-sign-in],[data-ci-passkey-second-factor],[data-ci-passkey-register]") : null;
    if (!button) return;
    event.preventDefault();
    if (button.hasAttribute("data-ci-passkey-sign-in")) run(button, () => passkeys.signIn(button.dataset.returnUrl || "/"));
    else if (button.hasAttribute("data-ci-passkey-second-factor"))
        run(button, () => passkeys.secondFactor(document.getElementById(button.dataset.rememberField || "")?.checked === true));
    else run(button, () => passkeys.register(null, field(button.dataset.nameField), field(button.dataset.passwordField)));
});

// Without WebAuthn (an old browser, or a page that is not a secure context) the buttons say so instead of failing later.
function markUnsupported() {
    if (supported()) return;
    for (const button of document.querySelectorAll("[data-ci-passkey-sign-in],[data-ci-passkey-second-factor],[data-ci-passkey-register]")) {
        button.setAttribute("disabled", "");
        showError(button, { ok: false, error: "unsupported" });
    }
}
if (document.readyState === "loading") document.addEventListener("DOMContentLoaded", markUnsupported); else markUnsupported();

window.ci = window.ci || {};
window.ci.passkeys = passkeys;

export { passkeys };
