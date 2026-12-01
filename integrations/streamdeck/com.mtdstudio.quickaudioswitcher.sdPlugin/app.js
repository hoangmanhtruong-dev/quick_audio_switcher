/**
 * Quick Audio Switcher - Elgato Stream Deck Plugin
 * (c) 2026 MTD Studio
 */

(function () {
    'use strict';

    // ==========================================
    // Plugin State & Global Configuration
    // ==========================================
    let sdWebSocket = null;
    let pluginUUID = null;
    let pluginGlobalSettings = {};
    const actionInstances = new Map(); // context -> instance state

    const QAS_DEFAULT_PORT = 49152;
    let qasPort = QAS_DEFAULT_PORT;
    let qasToken = null;
    let qasWebSocket = null;
    let qasWsReconnectTimer = null;
    let isQasConnected = false;

    // Cached states from QAS
    let cachedDevices = [];
    let cachedSessions = [];
    let cachedChatMix = { balance: 0.0, gameVolumeScale: 1.0, chatVolumeScale: 1.0, isActive: false };
    let cachedDefaultRenderId = null;
    let cachedDefaultCaptureId = null;
    let cachedMicMuted = false;
    let cachedActiveProfileId = null;
    let cachedActiveProfileName = null;

    // Action UUIDs
    const ACTION_DEVICE_TOGGLE = "com.mtdstudio.quickaudioswitcher.device-toggle";
    const ACTION_MIC_MUTE      = "com.mtdstudio.quickaudioswitcher.mic-mute";
    const ACTION_APP_VOLUME    = "com.mtdstudio.quickaudioswitcher.app-volume";
    const ACTION_CHATMIX       = "com.mtdstudio.quickaudioswitcher.chatmix";
    const ACTION_PROFILE_SWITCH= "com.mtdstudio.quickaudioswitcher.profile-switch";

    // ==========================================
    // Token Resolution
    // ==========================================
    function resolveApiToken() {
        // 1. Check URL query params (?token=... or ?apiToken=...)
        try {
            const urlParams = new URLSearchParams(window.location.search);
            const paramToken = urlParams.get('token') || urlParams.get('apiToken');
            if (paramToken) return paramToken.trim();

            const paramPort = urlParams.get('port') || urlParams.get('apiPort');
            if (paramPort && parseInt(paramPort, 10)) {
                qasPort = parseInt(paramPort, 10);
            }
        } catch (_) {}

        // 2. Check Plugin Global Settings
        if (pluginGlobalSettings && pluginGlobalSettings.apiToken) {
            return pluginGlobalSettings.apiToken.trim();
        }

        // 3. In Node.js / Electron / CEF with Node integration (common in desktop Stream Deck)
        try {
            if (typeof require !== 'undefined') {
                const fs = require('fs');
                const path = require('path');
                const appData = process.env.APPDATA || '';
                const localAppData = process.env.LOCALAPPDATA || '';

                const candidatePaths = [
                    path.join(appData, 'MTDStudio', 'QuickAudioSwitcher', 'settings.json'),
                    path.join(localAppData, 'QuickAudioSwitcher', 'Config', 'settings.json'),
                    path.join(appData, 'QuickAudioSwitcher', 'settings.json')
                ];

                for (const p of candidatePaths) {
                    if (fs.existsSync(p)) {
                        const raw = fs.readFileSync(p, 'utf8');
                        const json = JSON.parse(raw);
                        const token = json.LocalApiToken || json.localApiToken || json.apiToken;
                        if (token) return token.trim();
                    }
                }
            }
        } catch (_) {}

        return null;
    }

    // ==========================================
    // Quick Audio Switcher REST Client
    // ==========================================
    async function callQasApi(endpoint, method = 'GET', body = null) {
        if (!qasToken) {
            qasToken = resolveApiToken();
        }

        const url = `http://127.0.0.1:${qasPort}${endpoint}`;
        const headers = {
            'Content-Type': 'application/json'
        };
        if (qasToken) {
            headers['Authorization'] = `Bearer ${qasToken}`;
        }

        const options = {
            method: method.toUpperCase(),
            headers: headers
        };

        if (body && (options.method === 'POST' || options.method === 'PUT')) {
            options.body = JSON.stringify(body);
        }

        try {
            const response = await fetch(url, options);
            if (!response.ok) {
                console.warn(`[QAS API] ${method} ${endpoint} returned status ${response.status}`);
                return null;
            }
            return await response.json();
        } catch (err) {
            console.error(`[QAS API] Error ${method} ${endpoint}:`, err);
            return null;
        }
    }

    // ==========================================
    // Quick Audio Switcher WebSocket Client
    // ==========================================
    function connectQasWebSocket() {
        if (qasWebSocket && (qasWebSocket.readyState === WebSocket.OPEN || qasWebSocket.readyState === WebSocket.CONNECTING)) {
            return;
        }

        if (!qasToken) {
            qasToken = resolveApiToken();
        }

        const tokenQuery = qasToken ? `?token=${encodeURIComponent(qasToken)}` : '';
        const wsUrl = `ws://127.0.0.1:${qasPort}/ws${tokenQuery}`;

        try {
            qasWebSocket = new WebSocket(wsUrl);

            qasWebSocket.onopen = function () {
                console.log("[QAS WS] Connected to Local API WebSocket");
                isQasConnected = true;
                if (qasWsReconnectTimer) {
                    clearTimeout(qasWsReconnectTimer);
                    qasWsReconnectTimer = null;
                }
                // Initial sync
                refreshAllQasState();
            };

            qasWebSocket.onmessage = function (event) {
                try {
                    const message = JSON.parse(event.data);
                    handleQasEvent(message);
                } catch (err) {
                    console.error("[QAS WS] Failed to parse message:", err, event.data);
                }
            };

            qasWebSocket.onclose = function () {
                isQasConnected = false;
                scheduleQasReconnect();
            };

            qasWebSocket.onerror = function (err) {
                console.warn("[QAS WS] WebSocket error:", err);
                try { qasWebSocket.close(); } catch (_) {}
            };
        } catch (err) {
            console.error("[QAS WS] Exception connecting:", err);
            scheduleQasReconnect();
        }
    }

    function scheduleQasReconnect() {
        if (!qasWsReconnectTimer) {
            qasWsReconnectTimer = setTimeout(() => {
                qasWsReconnectTimer = null;
                connectQasWebSocket();
            }, 3000);
        }
    }

    // ==========================================
    // QAS Event Handling & UI Updates
    // ==========================================
    function handleQasEvent(msg) {
        if (!msg || !msg.type) return;

        switch (msg.type) {
            case "connected":
                refreshAllQasState();
                break;

            case "mic_muted":
                if (msg.data) {
                    cachedMicMuted = !!msg.data.isMuted;
                    updateAllMicMuteActions();
                }
                break;

            case "volume_changed":
                if (msg.data) {
                    handleVolumeChangedEvent(msg.data);
                }
                break;

            case "device_changed":
                refreshDevicesState();
                break;

            case "chatmix_changed":
                if (msg.data) {
                    cachedChatMix = {
                        balance: typeof msg.data.balance === 'number' ? msg.data.balance : 0.0,
                        gameVolumeScale: msg.data.gameVolumeScale || 1.0,
                        chatVolumeScale: msg.data.chatVolumeScale || 1.0,
                        isActive: !!msg.data.isActive
                    };
                    updateAllChatMixActions();
                }
                break;

            case "profile_changed":
                if (msg.data) {
                    cachedActiveProfileId = msg.data.profileId;
                    cachedActiveProfileName = msg.data.profileName;
                    updateAllProfileActions();
                }
                break;

            case "sessions_changed":
                refreshSessionsState();
                break;

            default:
                break;
        }
    }

    async function refreshAllQasState() {
        await Promise.all([
            refreshDevicesState(),
            refreshSessionsState(),
            refreshChatMixState(),
            refreshStatusState()
        ]);
        updateAllActionsUi();
    }

    async function refreshDevicesState() {
        const devices = await callQasApi('/api/v1/devices');
        if (Array.isArray(devices)) {
            cachedDevices = devices;
            const defRender = devices.find(d => d.dataFlow === 'render' && d.isDefaultMultimedia);
            if (defRender) cachedDefaultRenderId = defRender.id;

            const defCapture = devices.find(d => d.dataFlow === 'capture' && d.isDefaultCommunications)
                            || devices.find(d => d.dataFlow === 'capture' && d.isDefaultMultimedia);
            if (defCapture) {
                cachedDefaultCaptureId = defCapture.id;
                cachedMicMuted = !!defCapture.isMuted;
            }
            updateAllDeviceToggleActions();
            updateAllMicMuteActions();
        }
    }

    async function refreshSessionsState() {
        const sessions = await callQasApi('/api/v1/sessions');
        if (Array.isArray(sessions)) {
            cachedSessions = sessions;
            updateAllAppVolumeActions();
        }
    }

    async function refreshChatMixState() {
        const cm = await callQasApi('/api/v1/chatmix');
        if (cm) {
            cachedChatMix = {
                balance: typeof cm.balance === 'number' ? cm.balance : 0.0,
                gameVolumeScale: cm.gameVolumeScale ?? 1.0,
                chatVolumeScale: cm.chatVolumeScale ?? 1.0,
                isActive: !!cm.isActive
            };
            updateAllChatMixActions();
        }
    }

    async function refreshStatusState() {
        const status = await callQasApi('/api/v1/status');
        if (status) {
            cachedActiveProfileId = status.activeProfileId;
            cachedActiveProfileName = status.activeProfileName;
            if (typeof status.chatmixBalance === 'number') {
                cachedChatMix.balance = status.chatmixBalance;
            }
            updateAllProfileActions();
        }
    }

    function handleVolumeChangedEvent(data) {
        // If master volume changed
        if (data.deviceId) {
            const dev = cachedDevices.find(d => d.id === data.deviceId);
            if (dev) {
                dev.volumePercent = data.volumePercent;
                dev.masterVolume = data.volume;
                dev.isMuted = data.isMuted;
            }
        }
        // If session volume changed
        if (data.groupKey) {
            const sess = cachedSessions.find(s => s.groupKey === data.groupKey);
            if (sess) {
                sess.volumePercent = data.volumePercent;
                sess.volume = data.volume;
                sess.isMuted = data.isMuted;
            }
        }
        updateAllAppVolumeActions();
    }

    // ==========================================
    // UI Updating for Specific Action Types
    // ==========================================
    function updateAllActionsUi() {
        updateAllDeviceToggleActions();
        updateAllMicMuteActions();
        updateAllAppVolumeActions();
        updateAllChatMixActions();
        updateAllProfileActions();
    }

    function updateAllDeviceToggleActions() {
        for (const [context, inst] of actionInstances.entries()) {
            if (inst.action !== ACTION_DEVICE_TOGGLE) continue;

            const targetFlow = inst.settings.dataFlow || 'render';
            const role = inst.settings.role || 'multimedia';
            const targetId = inst.settings.targetDeviceId;

            const filteredDevices = cachedDevices.filter(d => d.dataFlow === targetFlow);
            let displayTitle = "";

            if (targetId && targetId !== "cycle") {
                const targetDev = filteredDevices.find(d => d.id === targetId);
                const isCurrent = targetDev && (targetDev.isDefaultMultimedia || targetDev.isDefaultCommunications);
                const name = targetDev ? (targetDev.customAlias || targetDev.name) : "Device";
                displayTitle = `${isCurrent ? "✓ " : ""}${truncateText(name, 10)}`;
            } else {
                // Cycle mode: show current default
                const cur = filteredDevices.find(d => d.isDefaultMultimedia || d.isDefaultCommunications);
                const name = cur ? (cur.customAlias || cur.name) : "Audio";
                displayTitle = `Cycle:\n${truncateText(name, 10)}`;
            }

            sdSetTitle(context, displayTitle);
        }
    }

    function updateAllMicMuteActions() {
        for (const [context, inst] of actionInstances.entries()) {
            if (inst.action !== ACTION_MIC_MUTE) continue;

            const state = cachedMicMuted ? 1 : 0; // 0 = LIVE, 1 = MUTED
            sdSetState(context, state);
            sdSetTitle(context, cachedMicMuted ? "MUTED" : "LIVE");
        }
    }

    function updateAllAppVolumeActions() {
        for (const [context, inst] of actionInstances.entries()) {
            if (inst.action !== ACTION_APP_VOLUME) continue;

            const target = (inst.settings.processName || "master").trim().toLowerCase();
            let vol = 100;
            let isMuted = false;
            let title = "Master";

            if (target === "master" || !inst.settings.processName) {
                title = "Master";
                const dev = cachedDevices.find(d => d.id === cachedDefaultRenderId);
                if (dev) {
                    vol = dev.volumePercent ?? Math.round((dev.masterVolume || 1.0) * 100);
                    isMuted = !!dev.isMuted;
                }
            } else {
                title = truncateText(inst.settings.processName.replace(/\.exe$/i, ''), 8);
                const cleanTarget = target.replace(/\.exe$/i, '');
                const sess = cachedSessions.find(s => {
                    const p = (s.processName || "").toLowerCase().replace(/\.exe$/i, '');
                    return p === cleanTarget || (s.displayName || "").toLowerCase() === cleanTarget;
                });
                if (sess) {
                    vol = sess.volumePercent ?? Math.round((sess.volume || 1.0) * 100);
                    isMuted = !!sess.isMuted;
                }
            }

            if (inst.controller === "Encoder") {
                sdSetFeedback(context, {
                    title: title,
                    value: isMuted ? "MUTED" : `${vol}%`,
                    indicator: {
                        value: vol,
                        bar_fill_c: isMuted ? "#ff4757" : "#00d2ff"
                    }
                });
            } else {
                sdSetTitle(context, `${title}\n${isMuted ? "MUTED" : vol + "%"}`);
            }
        }
    }

    function updateAllChatMixActions() {
        const bal = cachedChatMix.balance; // -1.0 to 1.0
        // Game % vs Chat %
        // -1.0: Game 100%, Chat 0%
        //  0.0: Game 100%, Chat 100% (50:50 balance)
        // +1.0: Game 0%, Chat 100%
        let gamePercent = 100;
        let chatPercent = 100;

        if (bal < 0) {
            gamePercent = 100;
            chatPercent = Math.max(0, Math.min(100, Math.round((1.0 + bal) * 100)));
        } else {
            chatPercent = 100;
            gamePercent = Math.max(0, Math.min(100, Math.round((1.0 - bal) * 100)));
        }

        const balIndicator = Math.round(((bal + 1.0) / 2.0) * 100); // 0 to 100

        for (const [context, inst] of actionInstances.entries()) {
            if (inst.action !== ACTION_CHATMIX) continue;

            if (inst.controller === "Encoder") {
                sdSetFeedback(context, {
                    title: "Chat-Mix",
                    value: `${gamePercent} | ${chatPercent}`,
                    indicator: {
                        value: balIndicator,
                        bar_fill_c: "#a855f7"
                    }
                });
            } else {
                sdSetTitle(context, `Chat-Mix\n🎮${gamePercent}\n🎧${chatPercent}`);
            }
        }
    }

    function updateAllProfileActions() {
        for (const [context, inst] of actionInstances.entries()) {
            if (inst.action !== ACTION_PROFILE_SWITCH) continue;

            const profileName = inst.settings.profileName || "Profile";
            const profileId = inst.settings.profileId;
            const isCurrent = (profileId && profileId === cachedActiveProfileId) ||
                              (profileName && profileName.toLowerCase() === (cachedActiveProfileName || "").toLowerCase());

            sdSetTitle(context, `${isCurrent ? "▶ " : ""}${truncateText(profileName, 9)}`);
        }
    }

    function truncateText(str, maxLen) {
        if (!str) return "";
        return str.length > maxLen ? str.substring(0, maxLen - 1) + "…" : str;
    }

    // ==========================================
    // Action Event Handlers (User Interactions)
    // ==========================================
    async function onKeyDown(context, action, payload) {
        const settings = payload.settings || {};

        switch (action) {
            case ACTION_DEVICE_TOGGLE:
                await handleDeviceTogglePress(context, settings);
                break;

            case ACTION_MIC_MUTE:
                await handleMicMutePress(context, settings);
                break;

            case ACTION_APP_VOLUME:
                await handleAppVolumeKeyPress(context, settings);
                break;

            case ACTION_CHATMIX:
                // Key press resets Chat-Mix 50:50
                await callQasApi('/api/v1/chatmix', 'POST', { reset: true });
                sdShowOk(context);
                break;

            case ACTION_PROFILE_SWITCH:
                await handleProfileSwitchPress(context, settings);
                break;

            default:
                break;
        }
    }

    async function handleDeviceTogglePress(context, settings) {
        const targetFlow = settings.dataFlow || 'render';
        const role = settings.role || 'all';
        const targetId = settings.targetDeviceId;

        const filtered = cachedDevices.filter(d => d.dataFlow === targetFlow);
        if (!filtered.length) {
            sdShowAlert(context);
            return;
        }

        let nextDeviceId = null;

        if (targetId && targetId !== "cycle") {
            nextDeviceId = targetId;
        } else {
            // Cycle through available devices
            const curIdx = filtered.findIndex(d => d.isDefaultMultimedia || d.isDefaultCommunications);
            const nextIdx = (curIdx + 1) % filtered.length;
            nextDeviceId = filtered[nextIdx].id;
        }

        if (nextDeviceId) {
            const resp = await callQasApi('/api/v1/devices/switch', 'POST', {
                deviceId: nextDeviceId,
                role: role
            });
            if (resp && resp.success) {
                sdShowOk(context);
                refreshDevicesState();
            } else {
                sdShowAlert(context);
            }
        }
    }

    async function handleMicMutePress(context, settings) {
        const resp = await callQasApi('/api/v1/devices/toggle-mute', 'POST', {
            dataFlow: 'capture',
            deviceId: settings.deviceId || null
        });

        if (resp && resp.success) {
            cachedMicMuted = !!resp.isMuted;
            updateAllMicMuteActions();
            sdShowOk(context);
        } else {
            sdShowAlert(context);
        }
    }

    async function handleAppVolumeKeyPress(context, settings) {
        const target = (settings.processName || "master").trim();
        const step = parseInt(settings.stepPercent, 10) || 5;

        // Pressing keypad toggles mute or steps volume depending on setting
        const toggleMute = settings.keyAction !== "step";

        if (toggleMute) {
            const isMaster = target.toLowerCase() === "master";
            if (isMaster) {
                const resp = await callQasApi('/api/v1/devices/toggle-mute', 'POST', { dataFlow: 'render' });
                if (resp && resp.success) {
                    sdShowOk(context);
                    refreshDevicesState();
                } else {
                    sdShowAlert(context);
                }
            } else {
                // Find session to check mute state
                const sess = cachedSessions.find(s => (s.processName || "").toLowerCase() === target.toLowerCase());
                const curMute = sess ? !!sess.isMuted : false;
                const resp = await callQasApi('/api/v1/sessions/volume', 'POST', {
                    processName: target,
                    isMuted: !curMute
                });
                if (resp && resp.success) {
                    sdShowOk(context);
                    refreshSessionsState();
                } else {
                    sdShowAlert(context);
                }
            }
        } else {
            // Step volume up
            const resp = await callQasApi('/api/v1/sessions/volume', 'POST', {
                processName: target,
                isDelta: true,
                deltaPercent: step
            });
            if (resp && resp.success) {
                sdShowOk(context);
            } else {
                sdShowAlert(context);
            }
        }
    }

    async function handleProfileSwitchPress(context, settings) {
        const profileId = settings.profileId;
        const profileName = settings.profileName;

        if (!profileId && !profileName) {
            sdShowAlert(context);
            return;
        }

        const resp = await callQasApi('/api/v1/profiles/apply', 'POST', {
            profileId: profileId || null,
            profileName: profileName || null
        });

        if (resp && resp.success) {
            cachedActiveProfileId = resp.profileId;
            cachedActiveProfileName = resp.profileName;
            updateAllProfileActions();
            sdShowOk(context);
        } else {
            sdShowAlert(context);
        }
    }

    // ==========================================
    // Encoder (Rotary Dial) Handlers for Stream Deck +
    // ==========================================
    async function onDialRotate(context, action, payload) {
        const settings = payload.settings || {};
        const ticks = payload.ticks || 0;

        switch (action) {
            case ACTION_APP_VOLUME: {
                const step = parseInt(settings.stepPercent, 10) || 5;
                const delta = ticks * step;
                const target = (settings.processName || "master").trim();

                await callQasApi('/api/v1/sessions/volume', 'POST', {
                    processName: target,
                    isDelta: true,
                    deltaPercent: delta
                });
                break;
            }

            case ACTION_CHATMIX: {
                // Rotary dial adjusts Game vs Chat balance
                const step = parseFloat(settings.step) || 0.05;
                const delta = ticks * step;

                await callQasApi('/api/v1/chatmix', 'POST', {
                    delta: delta
                });
                break;
            }

            default:
                break;
        }
    }

    async function onDialPress(context, action, payload) {
        const settings = payload.settings || {};

        switch (action) {
            case ACTION_CHATMIX:
                // Press to reset 50:50
                await callQasApi('/api/v1/chatmix', 'POST', { reset: true });
                sdShowOk(context);
                break;

            case ACTION_APP_VOLUME: {
                // Press encoder to toggle mute
                const target = (settings.processName || "master").trim();
                if (target.toLowerCase() === "master") {
                    await callQasApi('/api/v1/devices/toggle-mute', 'POST', { dataFlow: 'render' });
                } else {
                    const sess = cachedSessions.find(s => (s.processName || "").toLowerCase() === target.toLowerCase());
                    const curMute = sess ? !!sess.isMuted : false;
                    await callQasApi('/api/v1/sessions/volume', 'POST', {
                        processName: target,
                        isMuted: !curMute
                    });
                }
                break;
            }

            default:
                break;
        }
    }

    async function onTouchTap(context, action, payload) {
        // Touch strip tap on Stream Deck +
        switch (action) {
            case ACTION_CHATMIX:
                await callQasApi('/api/v1/chatmix', 'POST', { reset: true });
                break;

            case ACTION_APP_VOLUME: {
                // Reset volume to 100% on touch
                const target = (payload.settings?.processName || "master").trim();
                await callQasApi('/api/v1/sessions/volume', 'POST', {
                    processName: target,
                    isDelta: false,
                    volumePercent: 100
                });
                break;
            }

            default:
                break;
        }
    }

    // ==========================================
    // Elgato Stream Deck WebSocket Protocol
    // ==========================================
    function connectStreamDeckWebSocket(inPort, inPluginUUID, inRegisterEvent, inInfo) {
        pluginUUID = inPluginUUID;
        const websocket = new WebSocket(`ws://127.0.0.1:${inPort}`);
        sdWebSocket = websocket;

        websocket.onopen = function () {
            // Register plugin with Stream Deck
            const registerPayload = {
                event: inRegisterEvent,
                uuid: inPluginUUID
            };
            websocket.send(JSON.stringify(registerPayload));

            // Request global settings
            sdGetGlobalSettings();

            // Connect to QAS Local API
            connectQasWebSocket();
        };

        websocket.onmessage = function (event) {
            try {
                const data = JSON.parse(event.data);
                handleStreamDeckEvent(data);
            } catch (err) {
                console.error("[SD WS] Error parsing message:", err);
            }
        };

        websocket.onclose = function () {
            console.log("[SD WS] Stream Deck connection closed");
        };

        websocket.onerror = function (err) {
            console.error("[SD WS] WebSocket error:", err);
        };
    }

    function handleStreamDeckEvent(data) {
        const event = data.event;
        const action = data.action;
        const context = data.context;
        const payload = data.payload || {};

        switch (event) {
            case "willAppear":
                actionInstances.set(context, {
                    action: action,
                    context: context,
                    controller: payload.controller || "Keypad",
                    settings: payload.settings || {},
                    coordinates: payload.coordinates
                });
                // Initial render for this instance
                updateAllActionsUi();
                break;

            case "willDisappear":
                actionInstances.delete(context);
                break;

            case "didReceiveSettings":
                if (actionInstances.has(context)) {
                    actionInstances.get(context).settings = payload.settings || {};
                    updateAllActionsUi();
                }
                break;

            case "didReceiveGlobalSettings":
                pluginGlobalSettings = payload.settings || {};
                if (pluginGlobalSettings.apiPort) {
                    qasPort = parseInt(pluginGlobalSettings.apiPort, 10) || QAS_DEFAULT_PORT;
                }
                if (pluginGlobalSettings.apiToken) {
                    qasToken = pluginGlobalSettings.apiToken.trim();
                }
                connectQasWebSocket();
                break;

            case "keyDown":
                onKeyDown(context, action, payload);
                break;

            case "keyUp":
                break;

            case "dialRotate":
                onDialRotate(context, action, payload);
                break;

            case "dialDown":
                onDialPress(context, action, payload);
                break;

            case "touchTap":
                onTouchTap(context, action, payload);
                break;

            case "sendToPlugin":
                if (payload.event === "saveSettings") {
                    sdSetSettings(context, payload.settings);
                    if (actionInstances.has(context)) {
                        actionInstances.get(context).settings = payload.settings;
                        updateAllActionsUi();
                    }
                }
                break;

            default:
                break;
        }
    }

    // ==========================================
    // Outbound Stream Deck Commands
    // ==========================================
    function sdSend(obj) {
        if (sdWebSocket && sdWebSocket.readyState === WebSocket.OPEN) {
            sdWebSocket.send(JSON.stringify(obj));
        }
    }

    function sdSetTitle(context, title) {
        sdSend({
            event: "setTitle",
            context: context,
            payload: {
                title: title,
                target: 0
            }
        });
    }

    function sdSetState(context, state) {
        sdSend({
            event: "setState",
            context: context,
            payload: {
                state: state
            }
        });
    }

    function sdSetFeedback(context, payload) {
        sdSend({
            event: "setFeedback",
            context: context,
            payload: payload
        });
    }

    function sdShowOk(context) {
        sdSend({
            event: "showOk",
            context: context
        });
    }

    function sdShowAlert(context) {
        sdSend({
            event: "showAlert",
            context: context
        });
    }

    function sdGetGlobalSettings() {
        if (!pluginUUID) return;
        sdSend({
            event: "getGlobalSettings",
            context: pluginUUID
        });
    }

    function sdSetSettings(context, settings) {
        sdSend({
            event: "setSettings",
            context: context,
            payload: settings
        });
    }

    // ==========================================
    // Plugin Initialization Hook
    // ==========================================
    window.connectElgatoStreamDeckSocket = function (inPort, inPluginUUID, inRegisterEvent, inInfo) {
        connectStreamDeckWebSocket(inPort, inPluginUUID, inRegisterEvent, inInfo);
    };

    // Auto-detect CLI args passed via URL parameters (standalone / CEF launch fallback)
    document.addEventListener("DOMContentLoaded", function () {
        const urlParams = new URLSearchParams(window.location.search);
        const port = urlParams.get("port");
        const uuid = urlParams.get("pluginUUID");
        const regEvent = urlParams.get("registerEvent") || "registerPlugin";
        const info = urlParams.get("info");

        if (port && uuid && !sdWebSocket) {
            connectStreamDeckWebSocket(port, uuid, regEvent, info);
        }
    });

})();
