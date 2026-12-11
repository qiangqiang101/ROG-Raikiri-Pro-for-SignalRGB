// ASUS ROG Raikiri Pro for SignalRGB - Network page panel
// SPDX-License-Identifier: GPL-2.0-or-later
Item {
	anchors.fill: parent

	Column {
		width: parent.width
		height: parent.height
		spacing: 0

		// How it works
		Rectangle {
			width: 450
			height: 112
			color: "#141414"
			radius: 5

			Column {
				x: 10
				y: 10
				width: parent.width - 20
				spacing: 4

				Text {
					color: theme.primarytextcolor
					text: "ASUS ROG Raikiri Pro"
					font.pixelSize: 16
					font.family: "Poppins"
					font.bold: true
				}

				Text {
					width: parent.width
					color: theme.primarytextcolor
					wrapMode: Text.WordWrap
					text: "Lighting is sent through RaikiriBridge.exe on 127.0.0.1:29170. Connect the controller by USB cable and keep RaikiriBridge running as administrator (scripts\\install.ps1 sets this up). The device appears below automatically."
					font.pixelSize: 12
					font.family: "Poppins"
				}
			}
		}

		Item {
			width: 1
			height: 10
		}

		Text {
			visible: controllerList.count === 0
			color: theme.primarytextcolor
			text: "Waiting for RaikiriBridge to report a connected controller..."
			font.pixelSize: 12
			font.family: "Poppins"
		}

		ListView {
			id: controllerList
			model: service.controllers
			width: 450
			height: parent.height - 140
			spacing: 10
			clip: true

			delegate: Item {
				width: 450
				height: 70
				property var device: model.modelData.obj

				Rectangle {
					anchors.fill: parent
					color: device.elevated ? "#003EFF" : "#5A4A00"
					radius: 5
				}

				// Same image as ImageUrl() in ASUS_ROG_Raikiri_Pro.js
				Image {
					id: deviceImage
					x: 8
					anchors.verticalCenter: parent.verticalCenter
					width: 54
					height: 54
					source: "https://raw.githubusercontent.com/qiangqiang101/ROG-Raikiri-Pro-for-SignalRGB/main/image/raikiri-pro.png"
					fillMode: Image.PreserveAspectFit
					smooth: true
					mipmap: true
				}

				Column {
					x: deviceImage.x + deviceImage.width + 8
					y: 8
					width: parent.width - x - 10
					spacing: 2

					Text {
						color: theme.primarytextcolor
						text: device.name
						font.pixelSize: 16
						font.family: "Poppins"
						font.bold: true
					}

					Text {
						color: theme.primarytextcolor
						text: "Firmware " + device.firmware + "  -  UDP port " + device.udpPort
						font.pixelSize: 12
						font.family: "Poppins"
					}

					Text {
						color: theme.primarytextcolor
						text: device.elevated ? "RaikiriBridge is running as administrator" : "RaikiriBridge is NOT elevated: lighting updates will be dropped"
						font.pixelSize: 12
						font.family: "Poppins"
						font.bold: !device.elevated
					}
				}
			}
		}
	}
}
