(() => {
    const config = document.currentScript.dataset;
    const panel = document.querySelector("[data-booking-push-panel]");
    const enable = panel?.querySelector("[data-booking-push-enable]");
    const disable = panel?.querySelector("[data-booking-push-disable]");
    const status = panel?.querySelector("[data-booking-push-status]");
    const csrf = document.querySelector("[data-booking-push-config] input[name='__RequestVerificationToken']");
    const key = `paws.bookingPush.${config.appId}`;
    const scope = new URL(config.scope, location.origin).href;
    let client;

    function browserAccount() {
        try { return localStorage.getItem(key); }
        catch { return null; }
    }

    function timed(promise, milliseconds) {
        let timer;
        const timeout = new Promise((_, reject) => {
            timer = setTimeout(() => reject(new Error("Notification service timed out.")), milliseconds);
        });
        return Promise.race([promise, timeout]).finally(() => clearTimeout(timer));
    }

    async function post(url, additional = {}) {
        const formToken = csrf ?? disable?.querySelector("input[name='__RequestVerificationToken']");
        const body = new URLSearchParams({ __RequestVerificationToken: formToken?.value ?? "", ...additional });
        const controller = new AbortController();
        const timeout = setTimeout(() => controller.abort(), 10000);
        let response;
        try {
            response = await fetch(url, {
                method: "POST", body, credentials: "same-origin", cache: "no-store", redirect: "error",
                signal: controller.signal
            });
        } finally { clearTimeout(timeout); }
        if (!response.ok) throw new Error("Booking notification request could not be completed.");
        return response.status === 204 ? undefined : response.json();
    }

    function loadClient() {
        return client ??= new Promise((resolve, reject) => {
            window.OneSignalDeferred = window.OneSignalDeferred || [];
            const deferred = window.OneSignalDeferred;
            const initialize = async signal => {
                try {
                    await signal.init({
                        appId: config.appId,
                        allowLocalhostAsSecureOrigin: config.allowLocalhost === "true",
                        serviceWorkerPath: config.worker,
                        serviceWorkerParam: { scope: config.scope },
                        autoResubscribe: false,
                        welcomeNotification: { disable: true },
                        notifyButton: { enable: false },
                        promptOptions: { slidedown: { prompts: [{ type: "push", autoPrompt: false }] } }
                    });
                    signal.User.addEventListener("userJwtInvalidated", async event => {
                        if (!config.account || browserAccount() !== config.account || !csrf) return;
                        try {
                            const identity = await post(config.identity);
                            if (browserAccount() === config.account && event.externalId === identity.externalId)
                                await signal.updateUserJwt(event.externalId, identity.token);
                        } catch {
                            // The account may have opted out or ended its session.
                        }
                    });
                    resolve(signal);
                } catch (error) { reject(error); }
            };
            deferred.push(initialize);
            const script = document.createElement("script");
            script.src = "https://cdn.onesignal.com/sdks/web/v16/OneSignalSDK.page.js";
            script.async = true;
            script.onerror = () => {
                script.remove();
                const index = Array.isArray(deferred) ? deferred.indexOf(initialize) : -1;
                if (index >= 0) deferred.splice(index, 1);
                client = undefined;
                reject(new Error("Could not load the notification client."));
            };
            document.head.append(script);
        });
    }

    function hasSubscription(signal) {
        const push = signal.User.PushSubscription;
        return Boolean(push.optedIn && push.id && push.token && signal.User.externalId === config.account.replace(/-/g, "").toLowerCase());
    }

    async function waitForSubscription(signal) {
        const push = signal.User.PushSubscription;
        if (hasSubscription(signal)) return true;
        let listener;
        try {
            return await timed(new Promise(resolve => {
                listener = () => { if (hasSubscription(signal)) resolve(true); };
                push.addEventListener("change", listener);
                listener();
            }), 15000);
        } catch {
            return hasSubscription(signal);
        } finally {
            push.removeEventListener("change", listener);
        }
    }

    async function clearBrowser() {
        const remembered = browserAccount();
        if (!remembered) return true;
        try {
            const signal = await timed(loadClient(), 2500);
            await timed(signal.logout(), 2500);
        } catch {
            // Revoke browser delivery locally when the SDK or its network is unavailable.
            try {
                const registration = await navigator.serviceWorker.getRegistration(scope);
                if (registration?.scope === scope) {
                    const subscription = await registration.pushManager.getSubscription();
                    if (subscription && !await timed(subscription.unsubscribe(), 1500) &&
                        await registration.pushManager.getSubscription()) return false;
                }
            } catch {
                // Keep the marker so a later visit retries cleanup.
                return false;
            }
        }
        if (browserAccount() === remembered) localStorage.removeItem(key);
        return !browserAccount();
    }

    function setStatus(message, accountEnabled, activeOnBrowser) {
        if (!panel) return;
        status.textContent = message;
        panel.dataset.accountEnabled = String(accountEnabled);
        if (enable) enable.hidden = activeOnBrowser;
        disable.hidden = !accountEnabled;
    }

    // The public layout also detaches the browser after password changes and expired sessions.
    const remembered = browserAccount();
    const cleanup = remembered && remembered !== config.account ? clearBrowser() : Promise.resolve(true);
    if (enable) {
        enable.hidden = false;
        if (remembered === config.account && panel.dataset.accountEnabled === "true" &&
            window.Notification?.permission === "granted") {
            setStatus("Checking notifications on this browser.", true, false);
            timed(loadClient(), 10000).then(signal => {
                if (panel.dataset.accountEnabled === "true" && browserAccount() === config.account) {
                    const active = hasSubscription(signal);
                    setStatus(active ? "Booking notifications are enabled on this browser." :
                        "Booking notifications are enabled for your account.", true, active);
                }
            }).catch(() => {
                if (panel.dataset.accountEnabled === "true")
                    setStatus("Could not check notifications on this browser.", true, false);
            });
        }

        enable.addEventListener("click", async () => {
            const alreadyEnabled = panel.dataset.accountEnabled === "true";
            if (!("Notification" in window) || !("PushManager" in window) || !navigator.serviceWorker) {
                setStatus("This browser cannot receive push notifications.", alreadyEnabled, false);
                return;
            }

            enable.disabled = true;
            let accountEnabled = alreadyEnabled;
            try {
                // Keep the native permission request tied to the user's click.
                const permission = Notification.permission === "default"
                    ? await Notification.requestPermission() : Notification.permission;
                if (permission !== "granted") {
                    const message = permission === "denied"
                        ? "Notifications are blocked. You can change permission in your browser’s site settings."
                        : "Notifications are off for this browser.";
                    setStatus(message, accountEnabled, false);
                    return;
                }

                if (!await cleanup && !await clearBrowser()) throw new Error("The previous browser account is still connected.");
                const signal = await timed(loadClient(), 10000);
                if (!signal.Notifications.isPushSupported()) throw new Error("Push is not supported.");
                localStorage.setItem(key, config.account);
                const identity = await post(config.enable);
                accountEnabled = true;
                if (signal.User.externalId && signal.User.externalId !== identity.externalId)
                    await timed(signal.logout(), 2500);
                // Native permission alone does not register a push endpoint. Avoid
                // sending an empty Chrome subscription with the verified login.
                if (!signal.User.PushSubscription.token) {
                    await timed(signal.Notifications.requestPermission(), 30000);
                    if (!signal.User.PushSubscription.token) {
                        setStatus("This browser has not registered a push token. Reload and try again.", true, false);
                        return;
                    }
                }
                await timed(signal.login(identity.externalId, identity.token), 20000);
                // Token registration can outlast the login request. Keep the verified
                // identity during a delay and let the user retry from the account.
                try {
                    await timed(signal.User.PushSubscription.optIn(), 30000);
                    if (!await waitForSubscription(signal)) throw new Error("Registration pending");
                } catch {
                    setStatus("This browser has no confirmed push subscription yet. Reload and try again.", true, false);
                    return;
                }
                setStatus("Booking notifications are enabled on this browser.", true, true);
            } catch {
                await clearBrowser();
                setStatus("Could not enable notifications on this browser. Reload this page and try again.", accountEnabled, false);
            } finally {
                enable.disabled = false;
            }
        });
    }

    disable?.addEventListener("submit", async event => {
        event.preventDefault();
        const button = disable.querySelector("button");
        button.disabled = true;
        if (enable) enable.disabled = true;
        try {
            await post(disable.action, { background: "true" });
            await clearBrowser();
            setStatus("Booking notifications are off for your account.", false, false);
            enable?.focus();
        } catch {
            status.textContent = "Could not turn off notifications. Please try again.";
        } finally {
            button.disabled = false;
            if (enable) enable.disabled = false;
        }
    });

    document.querySelector("[data-booking-push-sign-out]")?.addEventListener("submit", async event => {
        if (!browserAccount()) return;
        event.preventDefault();
        const form = event.currentTarget;
        event.submitter?.setAttribute("disabled", "");
        try { await clearBrowser(); }
        finally { HTMLFormElement.prototype.submit.call(form); }
    });
})();
