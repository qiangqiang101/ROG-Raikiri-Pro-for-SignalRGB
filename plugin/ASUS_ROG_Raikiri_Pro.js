// ASUS ROG Raikiri Pro for SignalRGB
// SPDX-License-Identifier: GPL-2.0-or-later
//
// The Raikiri Pro is an Xbox (GIP) controller with no HID interface on Windows, so
// SignalRGB cannot reach it directly. This network plugin sends LED frames over UDP
// to RaikiriBridge.exe on 127.0.0.1, which forwards them through the Windows
// controller API. RaikiriBridge must be running (as administrator) for this to work.

export function Name() { return "ASUS ROG Raikiri Pro"; }
export function Version() { return "1.0.0"; }
export function Type() { return "network"; }
export function Publisher() { return "Bartholomew Ho"; }
export function Size() { return [9, 10]; }
export function DefaultPosition() { return [0, 0]; }
export function DefaultScale() { return 8.0; }
export function DeviceType() { return "other"; }
export function ImageUrl() { return IMAGE_URL; }

/* global
controller:readonly
discovery:readonly
shutdownColor:readonly
LightingMode:readonly
forcedColor:readonly
*/
export function ControllableParameters() {
	return [
		{"property":"shutdownColor", "group":"lighting", "label":"Shutdown Color", description: "This color is applied to the device when the System, or SignalRGB is shutting down", "min":"0", "max":"360", "type":"color", "default":"#000000"},
		{"property":"LightingMode", "group":"lighting", "label":"Lighting Mode", description: "Determines where the device's RGB comes from. Canvas will pull from the active Effect, while Forced will override it to a specific color", "type":"combobox", "values":["Canvas", "Forced"], "default":"Canvas"},
		{"property":"forcedColor", "group":"lighting", "label":"Forced Color", description: "The color used when 'Forced' Lighting Mode is enabled", "min":"0", "max":"360", "type":"color", "default":"#009bde"},
	];
}

const BRIDGE_HOST = "127.0.0.1";
const BRIDGE_PORT = 29170;
const BIG_ENDIAN = 1;
const CONTROLLER_ID = "asus-rog-raikiri-pro";
// Also used by ASUS_ROG_Raikiri_Pro.qml; keep both in sync.
const IMAGE_URL = "https://raw.githubusercontent.com/qiangqiang101/ROG-Raikiri-Pro-for-SignalRGB/main/image/raikiri-pro.png";

// 14 LEDs in a lightning-bolt shape. LED 1 is the top-left end of the bolt.
const vLedNames = [
	"LED 1", "LED 2", "LED 3", "LED 4", "LED 5", "LED 6", "LED 7",
	"LED 8", "LED 9", "LED 10", "LED 11", "LED 12", "LED 13", "LED 14",
];

const vLedPositions = [
	[0, 0], [1, 1], [2, 2], [3, 3], [4, 4], [5, 5], [6, 4],
	[7, 4], [8, 5], [8, 6], [7, 7], [6, 7], [5, 8], [4, 9],
];

export function Initialize() {
	device.setName(controller.name);
	device.setImageFromUrl(IMAGE_URL);
	device.addFeature("udp");
	device.setSize(Size());
	device.setControllableLeds(vLedNames, vLedPositions);
	device.setFrameRateTarget(30);
}

export function Render() {
	sendColors();
}

export function Shutdown(SystemSuspending) {
	sendColors(SystemSuspending ? "#000000" : shutdownColor);
}

// Frame for RaikiriBridge: 'R' 'K' 0x01, then 14 x (R, G, B) in LED order.
function sendColors(overrideColor) {
	const packet = [0x52, 0x4B, 0x01];

	for (let iIdx = 0; iIdx < vLedPositions.length; iIdx++) {
		let color;

		if (overrideColor) {
			color = hexToRgb(overrideColor);
		} else if (LightingMode === "Forced") {
			color = hexToRgb(forcedColor);
		} else {
			color = device.color(vLedPositions[iIdx][0], vLedPositions[iIdx][1]);
		}

		packet.push(color[0], color[1], color[2]);
	}

	udp.send(BRIDGE_HOST, controller.udpPort, packet, BIG_ENDIAN);
}

function hexToRgb(hex) {
	const result = /^#?([a-f\d]{2})([a-f\d]{2})([a-f\d]{2})$/i.exec(hex);

	return [parseInt(result[1], 16), parseInt(result[2], 16), parseInt(result[3], 16)];
}

// -------------------------------------------<( Discovery Service )>--------------------------------------------------
// Polls RaikiriBridge's status endpoint and adds the device while the bridge reports
// a connected controller; removes it when the bridge stops or the controller is unplugged.

export function DiscoveryService() {
	this.lastPoll = 0;
	this.pollInterval = 3000;
	this.warnedNotElevated = false;

	this.Initialize = function () {
		service.log("Looking for RaikiriBridge on " + BRIDGE_HOST + ":" + BRIDGE_PORT);
	};

	this.Update = function () {
		const now = Date.now();

		if (now - this.lastPoll < this.pollInterval) {
			return;
		}

		this.lastPoll = now;

		const self = this;

		XmlHttp.Get(`http://${BRIDGE_HOST}:${BRIDGE_PORT}/info`, (xhr) => {
			if (xhr.readyState !== 4) {
				return;
			}

			let info = null;

			if (xhr.status === 200) {
				try {
					info = JSON.parse(xhr.response);
				} catch (ex) {
					service.log("Invalid response from RaikiriBridge: " + ex.message);
				}
			}

			self.handleInfo(info);
		});
	};

	this.handleInfo = function (info) {
		const existing = service.getController(CONTROLLER_ID);

		if (info && info.connected) {
			if (!info.elevated && !this.warnedNotElevated) {
				service.log("RaikiriBridge is not running as administrator; Windows will drop lighting updates. Start it elevated.");
				this.warnedNotElevated = true;
			}

			if (existing === undefined) {
				const raikiri = new RaikiriProController(info);
				service.addController(raikiri);
				service.announceController(raikiri);
				service.log("Raikiri Pro connected (firmware " + info.firmware + ")");
			} else {
				existing.updateWithInfo(info);
			}
		} else if (existing !== undefined) {
			for (const cont of service.controllers) {
				if (cont.id === CONTROLLER_ID) {
					service.removeController(cont);
				}
			}

			service.log(info ? "Raikiri Pro disconnected" : "RaikiriBridge is not running");
		}
	};
}

class RaikiriProController {
	constructor(info) {
		this.id = CONTROLLER_ID;
		this.name = "ASUS ROG Raikiri Pro";
		this.udpPort = info.udpPort || BRIDGE_PORT;
		this.firmware = info.firmware;
		this.elevated = info.elevated === true;
	}

	updateWithInfo(info) {
		const udpPort = info.udpPort || BRIDGE_PORT;
		const elevated = info.elevated === true;

		if (this.firmware !== info.firmware || this.udpPort !== udpPort || this.elevated !== elevated) {
			this.firmware = info.firmware;
			this.udpPort = udpPort;
			this.elevated = elevated;
			service.updateController(this);
		}
	}
}

class XmlHttp {
	static Get(url, callback, async = true) {
		const xhr = new XMLHttpRequest();
		xhr.open("GET", url, async);
		xhr.setRequestHeader("Accept", "application/json");
		xhr.onreadystatechange = callback.bind(null, xhr);
		xhr.send();
	}
}
