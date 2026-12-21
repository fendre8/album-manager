# Album Manager user guide

*[Magyar változat](hu.md)*

Album Manager turns a folder of mixed photos (from phones, cameras, chat apps, downloads,
screenshots) into a set of files that a photo lab can print as they are:

- every image cropped to the print's aspect ratio (3:2 for 10×15 cm), placed so that
  **heads are not cut off**;
- files named by the date the photo was taken (`20240712_183015.jpg`), so they sort in
  order;
- your photos are **never changed**: every edit is kept in a project file and applied only
  when you export.

This guide covers the whole process: [installing](#1-install), [creating a project](#2-create-a-project),
[checking the crops](#3-check-the-images), [fixing names and dates](#4-check-names-and-dates)
and [exporting for the lab](#5-export-for-the-lab).

> The screenshots use public domain NASA photos (the Apollo 11 crew) and test images, not
> anybody's personal photos.

## 1. Install

Album Manager needs Windows 11. Download it from the
[GitHub Releases page](https://github.com/fendre8/album-manager/releases) and follow
[INSTALL.md](../INSTALL.md):

1. Trust the project's certificate (`AlbumManager.cer`) once. This step needs an
   administrator.
2. Open `AlbumManager_x64.appinstaller` (`AlbumManager_arm64.appinstaller` on Arm PCs) and
   choose **Install**.

Installed that way, the app checks for new versions by itself and offers them.

The app is in English and Hungarian. It follows the Windows display language; to change it,
open **Settings** (the gear at the bottom left), pick a language and choose **Restart now**.

## 2. Create a project

![The Home page](images/en/01-home.png)

A project belongs to one photo folder. On the **Home** page:

- **New project from folder…** asks for the folder with your photos. Only the files directly
  in that folder are included, not those in its subfolders.
- **Open project…** opens an existing project file (`.albumproj`).
- **Recent projects** lists the projects you opened lately; the × removes one from the list
  (the project itself stays).

The project file is saved in an `_album-manager` folder inside the photo folder. Nothing else
is written next to your photos.

> **Tip:** work on a copy of the folder if the photos are also somewhere else, e.g. synced
> from your phone: Album Manager reads the photos many times, and a sync that changes them
> meanwhile shows up as changed images.

![Analysis running in a new project](images/en/02-analysing.png)

After the folder is scanned, the **analysis** starts in the background: it finds the faces
and compares the images to spot duplicates. You can keep working while it runs; **Cancel**
stops it, and **Analyse** continues later. Images that are not analysed yet show
*Analysing…* and get a centred crop for the time being.

Files that are not images, or are damaged, are listed under **Files that cannot be read**;
they are simply left out.

When you open a project again, the folder is scanned again: new photos are added, changed
ones are analysed again, and photos that are gone are marked as removed. The message at the
top says what changed.

## 3. Check the images

![The review grid](images/en/03-review.jpg)

The **Project** page shows every image with its planned crop: the bright frame is what will
be printed, the darkened part is cut off. The labels under each image say what may need a
look:

| Label | Meaning |
|---|---|
| **No face** | No face was found; the crop is centred. Check it if there are people in the photo. |
| **Faces don't fit** | The faces do not all fit in the print ratio; some are cut. |
| **Face at edge** | A face is close to the edge of the crop. |
| **Orientation** | The image is probably on its side. |
| **Low resolution** | The crop has fewer pixels than a sharp print needs at the export profile's print size and DPI (10×15 cm at 300 DPI needs 1772×1181). It can still be printed, but it may look soft. |
| **Duplicate?** | It looks like another image (e.g. the same photo sent through a chat app). Click it to [compare the copies](#compare-duplicates). Once you kept one copy it says **Duplicate (decided)**. |
| **No date** | No capture date was found; see [names and dates](#4-check-names-and-dates). |
| **Padded** | The whole image is kept, with bands added (screenshots, by default). |
| **Manual** | You changed it by hand. |
| **Excluded** | It will not be exported. |

Use the lists above the grid to narrow it down:

- **Show** filters by label. **Needs a look** shows every image with a warning, which is the
  quickest way through a big folder.
- **Source** shows only camera photos, screenshots, downloaded images, or unknown ones.
- **Faces** draws the detected faces on the images.
- **Exclude / include** (or the **X** key) leaves the selected images out of the export, or
  takes them back. Nothing is deleted.

### Change many images at once

Select several images with **Ctrl+click** and **Shift+click**, or press **Ctrl+A** for every
image shown. The number selected appears next to the filters. **Selection** (or a right
click on the grid) then acts on all of them:

| Action | Key | What it does |
|---|---|---|
| **Exclude / include** | X | Leaves the images out of the export, or takes them back. |
| **Fit: crop** / **Fit: pad** | C / P | Crops them, or keeps each whole image with bands in the profile's colour. |
| **Reset to automatic** | Ctrl+0 | Drops the manual crops and fit; rotations stay. |
| **Rotate left / right** | Ctrl+L / Ctrl+R | Turns every image by 90°. |
| **Set date…** | D | Gives every image the same date (a day, and optionally a time). |
| **Shift dates…** | Shift+D | Adds the same amount to each image's date, e.g. +1:00 for a camera an hour behind. Images without a date are left alone. |
| **Open in the naming view** | N | Shows the names and dates of the selected images. |
| **Compare duplicates…** | U | Opens the [comparison](#compare-duplicates) of the selected image's duplicate group. |

The keys work while the grid has the focus. Filters and selection go together: for example,
choose **Show: No face**, press **Ctrl+A**, then **P** to pad all of them. Each action is a
single step for **Ctrl+Z**, however many images it changed.

### Compare duplicates

The same picture often arrives twice: the camera original and a smaller copy sent through a
chat app. Click a **Duplicate?** label (or press **U** on the image) to see the copies of its
group side by side, or press **Review duplicates** above the grid to go through every group
that still needs a decision, one after another.

Under each copy you see its pixel size, file size, format, source, capture date and whether
it has EXIF data. The app suggests which copy to keep, with a coloured frame: the one with the
most pixels; if they are equal, the one whose file says when it was taken; then a camera
photo over a downloaded or chat copy.

| Action | Key | What it does |
|---|---|---|
| **Keep the suggestion** | K | Keeps the suggested copy and excludes the others. |
| **Keep this** | 1–9 | Keeps that copy (numbered from the left) and excludes the others. |
| **Not duplicates** | N | They are different pictures: the label goes away, also after the folder is read again. |
| Zoom | Ctrl+wheel, + / −, 0 | Zooms all copies together; drag, scroll or use the arrows to move around. **0** shows the whole picture. |
| Previous / next group | Page Up / Page Down | |
| Back to the grid | Esc | |

After a decision the next group opens. Nothing is deleted: the other copies are only
excluded from the export, and **Ctrl+Z** takes a decision back in one step.

### Fix a crop

Double-click an image (or select it and press **Enter**) to open the crop editor.

![The crop editor](images/en/04-crop-editor.jpg)

- **Drag** the frame to move it, or its corners to resize it. The ratio stays locked.
- With the keyboard: the **arrows** move the frame (**Shift** moves faster), **+** and **−**
  resize it, **Ctrl+←/→** rotate the image, **Page Up / Page Down** go to the previous or next
  image, **Esc** goes back to the grid.
- The rotate buttons turn the image by 90°.
- **Fit** chooses how the image fills the print:
  - **Automatic**: crop photos, pad screenshots;
  - **Crop**: cut the image to the ratio;
  - **Pad (nothing is cut)**: keep the whole image and fill the rest with a colour band;
  - **Pad, trim the surplus**: pad, then cut away dark empty margins the image already has
    (e.g. black bars around a screenshot of a video).
- **Reset to automatic** drops your changes to this image.

A yellow **Low resolution** bar tells you when the crop is too small for a sharp print at the
export profile's print size and DPI, and names both. Under the file name, the editor also
shows the largest print the crop is sharp for at that DPI, and the DPI it gets at the
profile's print size.

### Undo

Every change can be undone with **Ctrl+Z** and redone with **Ctrl+Y** (or the arrow buttons
next to the filters), as long as the project is open. Changes are saved automatically; there
is no Save button.

## 4. Check names and dates

![The naming view](images/en/05-naming.png)

The **Naming** page lists every image that will be exported, with its planned name, its
capture date and where that date comes from:

- **EXIF (taken)** or **EXIF (digitized)**: from the camera, the most reliable;
- **XMP**: from photo software;
- **File name**: read from names that phones and chat apps give, such as
  `IMG_20240712_183015.jpg`, `Screenshot_20240712-183015.png` or `IMG-20240712-WA0012.jpg`
  (WhatsApp, which gives only the day);
- **Manual**: you entered it;
- **No date**: none was found.

Exported files are named `YYYYMMdd_HHmmss.jpg`, so a lab or a photo viewer shows them in
the order they were taken. Photos from the same second get `_2`, `_3`.

Each row shows a small picture of the image, and the panel on the right a larger one of the
selected image, both as they will be exported (turned if you turned them). To see an image
large, press **Space**, double-click its row or click the picture in the panel. The arrow
keys step to the previous or next image, and **Esc** or **Space** closes the large view.

**Images without a date** (typical for images saved from chat apps) keep their original
names, and they would print out of order. To give them a date:

1. Use **Show → Without a date** to list them.
2. Select one or more images (Ctrl- and Shift-click work).
3. Pick the **Day**, and optionally the time (`18:30`), then choose **Set date**. The day
   alone is enough: the name then ends in `_000000`.

**Use modification time** offers the file's modification time as the date. Use it only if
you know it is right: copying or downloading a file often changes that time. **Automatic
date** drops the date you entered.

**Camera clocks**: if a camera's clock was wrong (a different time zone, or never set),
open **Camera clocks**, and enter how much to add to the dates of its images, e.g. `-1:00`
or `+2.03:00:00` (days.hours:minutes:seconds). Dates you entered by hand are not changed.

**Output name**: select one image to give it a name of your own, then choose **Set name**.
The app checks it right away (characters Windows does not allow, a name used twice).
**Automatic name** goes back to the date-based name.

## 5. Export for the lab

![The Export page](images/en/06-export.png)

### Choose the print size

Under **Profile**, pick the print size you will order:

- built-in presets: **10×15 cm (3:2)**, **13×18 cm (7:5)** and **15×20 cm (4:3)**, all at
  300 DPI;
- or type a size of your own under **Print size and resolution**. The **ratio** follows the
  size, but you can set it on its own.

The ratio decides the crops, and the print size decides the *Low resolution* warning. After
changing them, choose **Apply to the project**: the crops follow the new ratio at once. If
you have cropped some images by hand, the app asks whether to fit those to the new ratio or
reset them to automatic. **Discard changes** goes back to the project's current profile.

The **File** settings are fine for most labs as they are: JPEG, quality 95, 4:4:4 chroma,
converted to sRGB. Change them only if your lab asks for something else.

**Metadata**: **Keep EXIF** keeps the camera data in the exported files (the orientation is
reset, because the image is already upright); **Remove the GPS location** takes out where the
photo was taken, which is a good idea before you send the files to anyone.

To use the same settings in other projects, give them a name under **Save as your own
profile** and choose **Save**.

### Export

1. **Output folder**: the default is `_album-manager\export` inside the photo folder.
   **Browse…** chooses another one (not inside the photo folder), **Open** shows it in File
   Explorer.
2. Read the summary: how many images will be exported, and which are left out and why. If
   some are below the profile's DPI at its print size, the summary says how many, and
   **Show them** opens the grid filtered to *Low resolution*.
3. Choose **Start export**. It runs in the background; **Cancel** stops it without leaving
   half-written files.

#### Export again after corrections

The app remembers what it wrote into the folder (in `export-manifest.json`). When you export
into the same folder again, the page shows how many images are new, changed, unchanged and
obsolete, and **Start export** asks how to go on:

- **Write changes** writes only the new images and the changed ones: a different source file,
  crop, rotation, fit, name or profile, or a file that was edited or deleted in the folder.
  Unchanged files are not touched. **Rewrite all** writes every image again.
- Files of the same name that no export of the app wrote are kept (those images are
  skipped) unless you tick **Replace**.
- Files of images that you excluded, renamed or removed since are *obsolete*: keep them, move
  them to an `obsolete-<date>` subfolder, or delete them. Nothing is removed unless you choose
  so.
- Tick **Also copy the new and changed files** to get them in a `changes-<date>` subfolder as
  well, so you can send only those to the lab.

![The result of an export](images/en/07-export-done.png)

After the export, every file is checked: the ratio, the orientation and the size. The result
is shown on the page and written to `export-report.csv` in the output folder (it opens in
Excel), with a row for every image, including the DPI it gets at the print size. **Verify** checks the folder again later, **Open report**
opens the CSV.

### Send the files to the lab

Upload the contents of the output folder to the lab (on its website or in its app), or copy
it to a USB stick. When ordering:

- choose the same print size as your profile (e.g. 10×15 cm);
- turn off the lab's own automatic cropping or "fill" if it offers it: the images already
  have the right ratio;
- if the lab asks about borders, choose borderless.

## Settings and help

![Settings](images/en/08-settings.png)

**Settings** (the gear at the bottom left) has the language and, under **About**, the
version of the app and links to this guide, to new versions and release notes, and to the
page where you can report a problem or suggest an idea.

## Questions

**Are my photos changed?**
No. Album Manager only reads them. The project file and the exports are the only files it
writes.

**Can I move the photo folder?**
Yes, together with its `_album-manager` folder. The project file finds the photos relative
to itself.

**What happens if I add photos to the folder later?**
They are added the next time you open the project, and analysed in the background.

**Where are my own profiles and settings?**
In `%LOCALAPPDATA%\AlbumManager` (when installed as a package, Windows keeps them in the
app's own storage). Uninstalling the app removes them; your photos, projects and exports
stay.

**Something went wrong.**
Report it on the [issues page](https://github.com/fendre8/album-manager/issues) (also
under **Settings → About**). Never attach personal photos to a report.
