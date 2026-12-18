import QtQuick

// What the screen showed when the login screen took over: the messages of a
// starting Linux, in their places and colours. They move away upwards, line
// after line, and the login screen appears from behind them. Without them,
// as after a logout, nothing is shown.
Item {
    id: boot

    // From 0, the messages alone, to 1, the login screen alone.
    property real progress: 1
    property int frames: 0
    readonly property var screen: lines.item
    readonly property real cellWidth: screen ? width / screen.columns : 0
    readonly property real cellHeight: screen ? height / screen.rows : 0
    // The sixteen colours of the console.
    readonly property var colours: ["#000000", "#aa0000", "#00aa00", "#aa5500", "#0000aa", "#aa00aa", "#00aaaa", "#aaaaaa",
                                    "#555555", "#ff5555", "#55ff55", "#ffff55", "#5555ff", "#ff55ff", "#55ffff", "#ffffff"]
    visible: progress < 1

    Loader {
        id: lines
        source: "file:///run/linuxdeploy/Lines.qml"
    }

    Rectangle {
        anchors.fill: parent
        color: "black"
        opacity: 1 - Math.max(0, (boot.progress - 0.3) / 0.7)
    }

    Repeater {
        model: boot.progress < 1 && boot.screen ? boot.screen.lines : []

        Item {
            // The upper lines leave first.
            readonly property real gone: Math.max(0, Math.min(1, (boot.progress - 0.45 * index / boot.screen.rows) / 0.5))
            visible: gone < 1
            y: index * boot.cellHeight - gone * gone * boot.height * 0.16
            opacity: 1 - gone

            Repeater {
                model: modelData

                Text {
                    x: modelData[0] * boot.cellWidth
                    height: boot.cellHeight
                    verticalAlignment: Text.AlignVCenter
                    textFormat: Text.PlainText
                    text: modelData[1]
                    color: boot.colours[modelData[2]]
                    // A letter of this font is 0.6 times as wide as it is high.
                    font.family: "JetBrains Mono, monospace"
                    font.pixelSize: boot.cellWidth / 0.6
                    font.weight: modelData[2] > 7 ? Font.Bold : Font.Medium
                }
            }
        }
    }

    SequentialAnimation {
        id: play
        PauseAnimation { duration: 500 }
        NumberAnimation { target: boot; property: "progress"; from: 0; to: 1; duration: 1500; easing.type: Easing.InOutSine }
    }

    // The messages wait until the screen really shows them.
    Connections {
        target: boot.Window.window
        enabled: boot.progress === 0 && !play.running
        function onFrameSwapped() {
            boot.frames += 1
            if (boot.frames === 4)
                play.start()
        }
    }
    // Never in the way of logging in, whatever happens to the above.
    Timer {
        interval: 5000
        running: boot.progress === 0
        onTriggered: if (!play.running) play.start()
    }

    Component.onCompleted: {
        if (lines.status === Loader.Ready && screen.rows > 0 && screen.columns > 0 && Math.abs(Date.now() - screen.made) < 60000)
            progress = 0
    }
}
