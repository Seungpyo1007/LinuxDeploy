import QtQuick
import QtQuick.Shapes

// A login screen in the manner of Material 3, light and dark. The arrangement
// follows "material-you" of qylock (github.com/Darkkal44/qylock, GPL-3.0).
// The code and the background are LinuxDeploy's own.
Rectangle {
    id: root

    width: 1280
    height: 800
    color: ink.sky

    readonly property bool dark: config.dark === "true"
    readonly property bool upright: height > width
    readonly property real s: Math.min(height / (upright ? 1000 : 768), width / (upright ? 480 : 800))
    readonly property string language: Qt.locale().name.substring(0, 2)
    readonly property var words: ({
        ko: { password: "암호를 입력하세요", wrong: "암호가 맞지 않아요", caps: "Caps Lock이 켜져 있어요", sleep: "절전", restart: "재시동", off: "시스템 종료",
              desktop: "데스크톱", keyboard: "화면 키보드", open: "로그인", date: "M월 d일 dddd" },
        ja: { password: "パスワードを入力", wrong: "パスワードが違います", caps: "Caps Lock がオンです", sleep: "スリープ", restart: "再起動", off: "システム終了",
              desktop: "デスクトップ", keyboard: "画面キーボード", open: "ログイン", date: "M月d日 dddd" }
    })[language] || { password: "Enter your password", wrong: "Wrong password", caps: "Caps Lock is on", sleep: "Sleep", restart: "Restart", off: "Shut Down",
                      desktop: "Desktop", keyboard: "On-screen keyboard", open: "Log in", date: "dddd, MMMM d" }

    // One colour decides all the others, by their roles in Material 3. It is
    // given as its place on the colour wheel, from 0 to 359.
    readonly property real hue: (((Number(config.hue) || (dark ? 265 : 155)) % 360) + 360) % 360 / 360
    function tone(saturation, lightness, alpha) { return Qt.hsla(hue, saturation, lightness, alpha === undefined ? 1 : alpha) }
    readonly property var ink: dark
        ? ({ sky: tone(0.20, 0.09), surface: tone(0.16, 0.14, 0.9), field: tone(0.13, 0.22), tile: tone(0.14, 0.18, 0.9), badge: tone(0.14, 0.31),
             text: tone(0.30, 0.90), soft: tone(0.15, 0.72), primary: tone(1.0, 0.87), onPrimary: tone(0.42, 0.26),
             clock: tone(0.55, 0.92), clock2: tone(0.40, 0.82), wrong: "#ffb4ab" })
        : ({ sky: tone(0.50, 0.92), surface: tone(0.30, 0.96, 0.95), field: tone(0.30, 0.89), tile: tone(0.28, 0.93, 0.95), badge: tone(0.45, 0.83),
             text: tone(0.47, 0.15), soft: tone(0.17, 0.38), primary: tone(0.55, 0.20), onPrimary: "#ffffff",
             clock: tone(0.55, 0.16), clock2: tone(0.39, 0.27), wrong: "#ba1a1a" })

    property int person: Math.max(userModel.lastIndex, 0)
    property int session: Math.max(sessionModel.lastIndex, 0)
    property bool busy: false
    property string message: ""

    function login() {
        if (busy || password.text.length === 0) {
            password.forceActiveFocus()
            return
        }
        busy = true
        message = ""
        sddm.login(people.itemAt(person).name, password.text, session)
    }

    Connections {
        target: sddm
        function onLoginFailed() {
            root.busy = false
            root.message = root.words.wrong
            password.text = ""
            shake.restart()
            password.forceActiveFocus()
        }
    }

    Repeater {
        id: people
        model: userModel
        Item { readonly property string name: model.name; readonly property string title: model.realName || model.name }
    }
    Repeater {
        id: sessions
        model: sessionModel
        Item { readonly property string title: model.name }
    }

    // The background: hills in the light, two glows in the dark.
    component Hill: ShapePath {
        property color top
        property color bottom
        property string line
        strokeColor: "transparent"
        fillGradient: LinearGradient {
            y1: 300; y2: 800
            GradientStop { position: 0; color: top }
            GradientStop { position: 1; color: bottom }
        }
        PathSvg { path: line + " V800 H0 Z" }
    }
    Shape {
        visible: !root.dark && !config.background
        width: 1280
        height: 800
        transform: Scale { xScale: root.width / 1280; yScale: root.height / 800 }
        preferredRendererType: Shape.CurveRenderer
        Hill { top: root.tone(0.36, 0.78); bottom: root.tone(0.34, 0.74); line: "M0 300 C140 250 250 330 400 320 S700 210 860 285 S1130 320 1280 265" }
        Hill { top: root.tone(0.32, 0.68); bottom: root.tone(0.30, 0.66); line: "M0 400 C180 380 330 260 520 262 S860 400 1010 372 S1200 350 1280 380" }
        Hill { top: root.tone(0.24, 0.60); bottom: root.tone(0.22, 0.56); line: "M0 455 C170 500 300 430 470 425 S760 560 930 520 S1180 430 1280 440" }
        Hill { top: root.tone(0.20, 0.50); bottom: root.tone(0.20, 0.44); line: "M0 545 C150 500 280 520 420 560 S720 680 900 630 S1170 520 1280 530" }
        Hill { top: root.tone(0.26, 0.38); bottom: root.tone(0.34, 0.28); line: "M0 640 C200 590 340 650 520 690 S880 740 1040 680 S1210 610 1280 600" }
    }
    component Glow: Shape {
        id: glow
        property color shade
        visible: root.dark && !config.background
        height: width
        ShapePath {
            strokeColor: "transparent"
            fillGradient: RadialGradient {
                centerX: glow.width / 2; centerY: glow.width / 2
                focalX: centerX; focalY: centerY
                centerRadius: glow.width / 2
                GradientStop { position: 0; color: glow.shade }
                GradientStop { position: 1; color: "transparent" }
            }
            PathRectangle { width: glow.width; height: glow.width }
        }
    }
    Glow { width: root.width * 0.8; x: -width * 0.3; y: root.height - width * 0.62; shade: Qt.hsla((root.hue + 0.86) % 1, 0.48, 0.36, 0.55) }
    Glow { width: root.width * 0.8; x: root.width - width * 0.66; y: -width * 0.42; shade: Qt.hsla((root.hue + 0.08) % 1, 0.37, 0.40, 0.55) }

    Image {
        anchors.fill: parent
        source: config.background ? "file://" + config.background : ""
        fillMode: Image.PreserveAspectCrop
        sourceSize.height: root.height
        asynchronous: true
    }
    // Over a picture, so that the clock stays readable on any of them.
    Rectangle {
        anchors.fill: parent
        visible: !!config.background
        color: root.ink.sky
        opacity: 0.45
    }

    component Words: Text {
        color: root.ink.text
        font.family: root.language === "ja" ? "Noto Sans CJK JP" : "Noto Sans CJK KR"
        font.pixelSize: 13 * root.s
        font.weight: Font.Medium
        elide: Text.ElideRight
    }

    // Line drawings on a grid of 24, like the ones in the boot menu.
    component Icon: Item {
        id: icon
        property string path
        property color shade: root.ink.text
        height: width
        Shape {
            width: 24
            height: 24
            scale: icon.width / 24
            transformOrigin: Item.TopLeft
            preferredRendererType: Shape.CurveRenderer
            ShapePath {
                strokeColor: icon.shade
                strokeWidth: 1.9
                fillColor: "transparent"
                capStyle: ShapePath.RoundCap
                joinStyle: ShapePath.RoundJoin
                PathSvg { path: icon.path }
            }
        }
    }

    // A darker or lighter veil over what is pointed at or pressed.
    component Veil: Rectangle {
        property MouseArea over
        property bool focused: false
        anchors.fill: parent
        radius: parent.radius
        color: root.ink.text
        opacity: over.pressed ? 0.16 : over.containsMouse || focused ? 0.08 : 0
        Behavior on opacity { NumberAnimation { duration: 120 } }
    }

    component Tile: Rectangle {
        id: tile
        property string title
        property string hint
        property string path
        signal chosen()
        width: 182 * root.s
        height: 72 * root.s
        radius: touch.pressed ? 20 * root.s : height / 2
        color: root.ink.tile
        activeFocusOnTab: true
        Keys.onReturnPressed: chosen()
        Keys.onSpacePressed: chosen()
        Behavior on radius { NumberAnimation { duration: 160; easing.type: Easing.OutCubic } }

        Veil { over: touch; focused: tile.activeFocus }
        Rectangle {
            id: badge
            x: 13 * root.s
            anchors.verticalCenter: parent.verticalCenter
            width: 46 * root.s
            height: width
            radius: width / 2
            color: root.ink.badge
            Icon { anchors.centerIn: parent; width: 22 * root.s; path: tile.path }
        }
        Column {
            anchors { left: badge.right; leftMargin: 12 * root.s; right: parent.right; rightMargin: 14 * root.s; verticalCenter: parent.verticalCenter }
            Words { width: parent.width; text: tile.title; font.weight: Font.Bold }
            Words { width: parent.width; text: tile.hint; visible: text.length > 0; font.pixelSize: 11 * root.s; color: root.ink.soft }
        }
        MouseArea { id: touch; anchors.fill: parent; hoverEnabled: true; onClicked: tile.chosen() }
    }

    // The messages of a starting Linux lead into the screen. It works without.
    Loader { id: intro; anchors.fill: parent; z: 1000; source: "Boot.qml" }
    readonly property real arrive: intro.item ? Math.max(0, (intro.item.progress - 0.4) / 0.6) : 1

    Grid {
        id: all
        opacity: root.arrive
        transform: Translate { y: (1 - root.arrive) * 40 * root.s }
        columns: root.upright ? 1 : 2
        spacing: (root.upright ? 44 : 92) * root.s
        horizontalItemAlignment: Grid.AlignHCenter
        verticalItemAlignment: Grid.AlignVCenter
        anchors.horizontalCenter: parent.horizontalCenter
        y: panel.shown ? root.height - panel.height - height - 18 * root.s : (root.height - height) / 2
        Behavior on y { NumberAnimation { duration: 220; easing.type: Easing.OutCubic } }

        Column {
            spacing: 14 * root.s

            Column {
                spacing: -68 * root.s
                anchors.horizontalCenter: parent.horizontalCenter
                Words { id: hours; font.pixelSize: 138 * root.s; font.weight: Font.Bold; color: root.ink.clock }
                Words { id: minutes; font.pixelSize: 138 * root.s; font.weight: Font.Bold; color: root.ink.clock2 }
            }
            Rectangle {
                anchors.horizontalCenter: parent.horizontalCenter
                width: day.implicitWidth + 34 * root.s
                height: 40 * root.s
                radius: height / 2
                color: root.ink.badge
                Words { id: day; anchors.centerIn: parent; font.weight: Font.Bold }
            }
            Timer {
                interval: 1000
                repeat: true
                running: true
                triggeredOnStart: true
                onTriggered: {
                    var now = new Date()
                    hours.text = Qt.formatTime(now, "HH")
                    minutes.text = Qt.formatTime(now, "mm")
                    day.text = now.toLocaleDateString(Qt.locale(), root.words.date)
                }
            }
        }

        Column {
            spacing: 18 * root.s

            Grid {
                columns: 2
                spacing: 12 * root.s

                Tile {
                    visible: sddm.canPowerOff
                    title: root.words.off
                    path: "M12 3.5 V11.5 M7.4 6.2 A7.6 7.6 0 1 0 16.6 6.2"
                    onChosen: sddm.powerOff()
                }
                Tile {
                    visible: sddm.canReboot
                    title: root.words.restart
                    path: "M19.5 12 A7.5 7.5 0 1 1 16.5 6 M16.8 2.4 V6.3 H12.9"
                    onChosen: sddm.reboot()
                }
                Tile {
                    visible: sddm.canSuspend
                    title: root.words.sleep
                    path: "M20 14.5 A8.5 8.5 0 1 1 9.5 4 A6.8 6.8 0 0 0 20 14.5 Z"
                    onChosen: sddm.suspend()
                }
                Tile {
                    visible: sessions.count > 0
                    title: root.words.desktop
                    hint: sessions.count > root.session && sessions.itemAt(root.session) ? sessions.itemAt(root.session).title : ""
                    path: "M3.5 5 H20.5 V16 H3.5 Z M9 20 H15 M12 16 V20"
                    onChosen: root.session = (root.session + 1) % sessions.count
                }
            }

            Rectangle {
                width: 376 * root.s
                height: inside.height + 36 * root.s
                radius: 30 * root.s
                color: root.ink.surface
                transform: Translate { id: side }

                SequentialAnimation {
                    id: shake
                    loops: 2
                    NumberAnimation { target: side; property: "x"; to: 9 * root.s; duration: 45 }
                    NumberAnimation { target: side; property: "x"; to: -9 * root.s; duration: 90 }
                    NumberAnimation { target: side; property: "x"; to: 0; duration: 45 }
                }

                Column {
                    id: inside
                    anchors { left: parent.left; right: parent.right; top: parent.top; margins: 18 * root.s }
                    spacing: 12 * root.s

                    // Who logs in. With more people, a tap takes the next one.
                    Item {
                        width: parent.width
                        height: 40 * root.s
                        Rectangle {
                            id: face
                            width: parent.height
                            height: width
                            radius: width / 2
                            color: root.ink.badge
                            Words { anchors.centerIn: parent; text: who.text.charAt(0).toUpperCase(); font.pixelSize: 18 * root.s; font.weight: Font.Bold }
                        }
                        Words {
                            id: who
                            anchors { left: face.right; leftMargin: 12 * root.s; right: board.left; verticalCenter: parent.verticalCenter }
                            text: people.count > root.person && people.itemAt(root.person) ? people.itemAt(root.person).title : ""
                            font.pixelSize: 16 * root.s
                            font.weight: Font.Bold
                        }
                        MouseArea {
                            anchors { left: parent.left; right: board.left; top: parent.top; bottom: parent.bottom }
                            enabled: people.count > 1
                            onClicked: {
                                root.person = (root.person + 1) % people.count
                                root.message = ""
                                password.text = ""
                                password.forceActiveFocus()
                            }
                        }
                        Rectangle {
                            id: board
                            anchors.right: parent.right
                            width: visible ? parent.height : 0
                            height: parent.height
                            radius: height / 2
                            color: panel.shown ? root.ink.badge : "transparent"
                            visible: panel.status === Loader.Ready
                            Accessible.name: root.words.keyboard
                            Veil { over: type }
                            Icon {
                                anchors.centerIn: parent
                                width: 24 * root.s
                                path: "M3.5 6.5 H20.5 V17.5 H3.5 Z M7 10 H7.1 M10.3 10 H10.4 M13.6 10 H13.7 M16.9 10 H17 M8 14 H16"
                            }
                            MouseArea {
                                id: type
                                anchors.fill: parent
                                hoverEnabled: true
                                onClicked: {
                                    panel.shown = !panel.shown
                                    password.forceActiveFocus()
                                    if (panel.shown)
                                        Qt.inputMethod.show()
                                }
                            }
                        }
                    }

                    Rectangle {
                        width: parent.width
                        height: 50 * root.s
                        radius: height / 2
                        color: root.ink.field
                        border.width: 2 * root.s
                        border.color: root.message ? root.ink.wrong : password.activeFocus ? root.ink.primary : "transparent"

                        TextInput {
                            id: password
                            anchors { fill: parent; leftMargin: 22 * root.s; rightMargin: 22 * root.s }
                            verticalAlignment: TextInput.AlignVCenter
                            color: root.ink.text
                            selectionColor: root.ink.primary
                            font.pixelSize: 15 * root.s
                            font.letterSpacing: 3 * root.s
                            echoMode: TextInput.Password
                            passwordCharacter: "●"
                            inputMethodHints: Qt.ImhHiddenText | Qt.ImhSensitiveData | Qt.ImhNoPredictiveText | Qt.ImhNoAutoUppercase
                            clip: true
                            focus: true
                            enabled: !root.busy
                            onAccepted: root.login()
                            onTextEdited: root.message = ""
                            Keys.onEscapePressed: text = ""
                        }
                        Words {
                            anchors { left: parent.left; leftMargin: 26 * root.s; verticalCenter: parent.verticalCenter }
                            visible: password.text.length === 0
                            text: root.message || (keyboard.capsLock ? root.words.caps : root.words.password)
                            color: root.message ? root.ink.wrong : root.ink.soft
                        }
                    }

                    Rectangle {
                        width: parent.width
                        height: 46 * root.s
                        radius: enter.pressed ? 14 * root.s : height / 2
                        color: root.ink.primary
                        opacity: root.busy ? 0.6 : 1
                        Behavior on radius { NumberAnimation { duration: 160; easing.type: Easing.OutCubic } }
                        Words { anchors.centerIn: parent; text: root.words.open; color: root.ink.onPrimary; font.pixelSize: 14 * root.s; font.weight: Font.Bold }
                        MouseArea { id: enter; anchors.fill: parent; onClicked: root.login() }
                    }
                }
            }
        }
    }

    Loader {
        id: panel
        property bool shown: false
        width: Math.min(root.width, 900 * root.s)
        anchors.horizontalCenter: parent.horizontalCenter
        y: shown ? root.height - height : root.height
        source: "Keyboard.qml"
        Behavior on y { NumberAnimation { duration: 220; easing.type: Easing.OutCubic } }
    }

    Component.onCompleted: password.forceActiveFocus()
}
