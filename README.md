# RIR_PluginManager

![Plugin Manager](docs/screenshot-plugins.png)

[English](#english) · [Русский](#русский)

## English

**Revit crashes when you open Grasshopper?** Often one of the plugins is to blame. Plugin Manager shows which plugins don't suit your Revit and turns them off. Only inside Revit: in standalone Rhino all your plugins keep working.

- **Check:** one click, and every plugin gets a color.
- **Turn off:** uncheck the plugins you don't need and save the set as a profile.
- **Fix:** the add-in brings back missing icons of old plugins and helps avoid conflicts between plugins that share the same libraries.
- **Protect:** if a red plugin fails while Grasshopper opens, Revit keeps running. Use the **Grasshopper Profile** button for this.
- **After a crash:** if the suspect can be identified, the add-in names it and offers to turn it off.

🔴 will not load · 🟠 possible problems · ⚪ for information · 🟢 no notes

### Installation

You need Revit 2021–2027 with [Rhino.Inside.Revit](https://www.rhino3d.com/inside/revit/1.0/) and Rhino 7 or 8.

1. Close Revit.
2. Download the archive for your Revit version from [Releases](../../releases/latest).
3. Paste `%APPDATA%\Autodesk\Revit\Addins` into the Explorer address bar, open the folder of your Revit year and extract the archive there.
4. Start Revit and choose **Always Load**.

For Revit 2025 and 2026 there are two archives: check your update number in Help → About.

### How to use

1. On the **Rhino.Inside** tab click **Plugin Manager**, then **Check**.
2. Uncheck the red plugins.
3. Click **Apply and open Grasshopper**.

Next time just click **Grasshopper Profile**. To change the set after Grasshopper has opened, restart Revit.

A red plugin itself may still not work: it needs a version from its author that suits your Revit. Rhino plugins and Grasshopper 2 are not in the list.

Something wrong? Write in [Issues](../../issues). [Detailed guide](docs/GUIDE.md) (in Russian).

## Русский

**Revit вылетает, когда открываете Grasshopper?** Часто виноват один из плагинов. Plugin Manager показывает, какие плагины не подходят вашему Revit, и отключает их. Только внутри Revit: в обычном Rhino все плагины продолжают работать.

- **Проверка:** одно нажатие, и у каждого плагина свой цвет.
- **Отключение:** снимите флажки с ненужных плагинов и сохраните набор как профиль.
- **Исправление:** надстройка возвращает пропавшие иконки старых плагинов и помогает избежать конфликтов между плагинами с общими библиотеками.
- **Защита:** если красный плагин даст ошибку при открытии Grasshopper, Revit продолжит работать. Для этого открывайте кнопкой **«Grasshopper Профиль»**.
- **После вылета:** если виновника можно определить, надстройка назовёт его и предложит отключить.

🔴 не загрузится · 🟠 возможны проблемы · ⚪ к сведению · 🟢 замечаний нет

### Установка

Нужны Revit 2021–2027 с [Rhino.Inside.Revit](https://www.rhino3d.com/inside/revit/1.0/) и Rhino 7 или 8.

1. Закройте Revit.
2. Скачайте архив для своей версии Revit на странице [Releases](../../releases/latest).
3. Вставьте в адресную строку Проводника `%APPDATA%\Autodesk\Revit\Addins`, откройте папку с годом своего Revit и распакуйте архив туда.
4. Запустите Revit и выберите **«Всегда загружать»**.

Для Revit 2025 и 2026 есть по два архива: номер своего обновления смотрите в «Справка → О программе».

### Как пользоваться

1. На вкладке **Rhino.Inside** нажмите **Plugin Manager**, затем **«Проверить»**.
2. Снимите флажки с красных плагинов.
3. Нажмите **«Применить и открыть Grasshopper»**.

В следующий раз достаточно кнопки **«Grasshopper Профиль»**. Чтобы сменить набор, когда Grasshopper уже открыт, перезапустите Revit.

Сам красный плагин может так и не заработать: нужна его версия под ваш Revit от автора. Плагинов Rhino и Grasshopper 2 в списке нет.

Что-то не так? Напишите в [Issues](../../issues). [Подробное руководство](docs/GUIDE.md).
