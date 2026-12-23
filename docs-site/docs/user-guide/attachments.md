---
title: Attachments
description: "PDF, Word, PowerPoint, Excel files and images in your documentation: how ContextIndex indexes them with page, slide and sheet anchors, shows them in search results and chat answers, and lets you preview and download them."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

import Screenshot from '@site/src/components/Screenshot';

# Attachments

Documentation folders rarely contain Markdown alone: there are PDF manuals, slide decks, spreadsheets and screenshots, and Markdown pages
show images and link files. ContextIndex indexes these **attachments** too:

- the **text** of PDF files (page by page), Word files (paragraphs, headings and tables), PowerPoint files (slide text and speaker notes) and
  Excel files (the rows of every sheet) is searchable like any document, and every passage knows its **page, slide or sheet**;
- **images** (PNG, JPEG, GIF, WebP, BMP) are registered with their file name, size and dimensions, and with the **alt texts** of the pages that
  show them;
- a Markdown or HTML page that shows an image (`![Order flow](img/flow.png)`, `<img>`) or links a file (`[slides](deck.pptx)`,
  `[handbook](manual.pdf#page=3)`) is linked to that attachment in the knowledge graph.

So when you ask the chat *"show me the order flow diagram"* or search for a sentence of a PDF manual, the answer brings the attachment with it:
you can open it in the browser or download it.

Text recognition in images and scanned PDF pages (OCR) is not part of this: a scanned PDF is indexed with
its name and page structure only (its run lists it with the note that it has no text layer).

Arabic, Hebrew, Persian and Urdu text in PDF files is indexed in reading order. A PDF usually stores such a line as it is drawn, from left to
right; ContextIndex puts it back and turns Arabic presentation forms into ordinary letters, so that a search finds its words.

## How PDF files are read {#pdf-reader}

ContextIndex reads every PDF file with the PDF reader of ContextIndex Engine, in a short-lived process of its own with limits for memory
(1 GB), time (the time limit per file), pages (10,000) and text (8 million characters). A damaged or hostile file therefore cannot stop the
server: the file is listed as <span class="ci-ui" data-key="FileLimitReason_unreadable">Unreadable</span> with the limit or the problem (for
example a page tree or drawings nested deeper than the reader follows), and the next file is read. Files attached in the chat are always read
this way.

Indexed folders share these processes: one process reads up to 100 files one after the other and ends after them, at the latest after 5
minutes, so in our measurements a folder of many small PDF files is indexed at least as fast as by the previous reader inside the server
process. A file attached in the chat always gets a new process of its own, which reads no other file. Compared with that reader:

- A PDF file with more than 10,000 pages or 8 million characters of text is not indexed (the previous reader indexed its first part).
- Pages without text (scanned pages) are no part of their own; the attachment's number of pages is that of its last page with text. The
  author, subject and PDF version of the file are not recorded.
- A file with a damaged page is skipped as unreadable (the previous reader left out only that page).

Turning <span class="ci-ui" data-key="AttachmentPdfEngineReader">Read PDF files in a separate process</span> off brings back the previous
reader for indexed folders, without the protection; it stays for this release and is then removed. A change reads every indexed PDF file
again once.

## How Word, PowerPoint and Excel files are read {#office-reader}

ContextIndex reads these files with the readers of ContextIndex Engine. They go through a file piece by piece and refuse one whose content is nested more
than 256 levels deep or exceeds a limit: the file is listed as <span class="ci-ui" data-key="FileLimitReason_unreadable">Unreadable</span> with
the limit, and the next file is read. Files attached in the chat are always read this way. Compared with the previous readers:

- **Word:** the text of footnotes (after the paragraph that refers to them), of content controls and of tables inside tables is indexed too.
  Comments and deleted text are not indexed, as before.
- **PowerPoint:** a table row is one line, with its cell values separated by ` | `. The speaker notes follow the text of the slide without the
  label `Notes:`. Slides without text are no part of their own.
- **Excel:** hidden sheets are indexed, as before. Chart sheets are no part of their own and are not counted.
- A file with more than 8 million characters of text or 2 million cells is not indexed (the previous readers indexed its first part). The author
  and subject of the file are not recorded.

Turning <span class="ci-ui" data-key="AttachmentOfficeEngineReader">Read Office files with ContextIndex Engine</span> off brings back the previous readers
for indexed folders; they stay for this release and are then removed. A change reads every indexed Word, PowerPoint and Excel file again once.

## What is indexed {#what-is-indexed}

| Type | Files | Indexed | Anchor of a passage | Default maximum size |
|---|---|---|---|---|
| PDF | `.pdf` | The text of every page in reading order | `Page 3` | 100 MB |
| Word | `.docx` | Paragraphs, headings (as sections), tables and footnotes | the heading path (`Installation > Requirements`) | 50 MB |
| PowerPoint | `.pptx` | Title, text and speaker notes of every slide | `Slide 4 › Title` | 200 MB |
| Excel | `.xlsx` | The rows of every sheet (cell values separated by ` \| `) | `Sheet Revenue` | 50 MB |
| Images | `.png` `.jpg` `.jpeg` `.gif` `.webp` `.bmp` | Name, format, size, dimensions; the alt texts of the pages that show them | – | 25 MB |

Attachments are indexed in **documentation** and **mixed** folders. Code folders do not index them unless an administrator turns on
*Also in code folders* (code folders hold the icons and assets of applications). A folder with its own extension list indexes exactly those
extensions, attachments included.

The extracted text is the attachment's document: open it from a search result to read it page by page. Every page, slide or sheet starts with
a line such as `Page 3`, `Slide 4 › Title` or `Sheet Revenue`, so you and AI agents always see where a passage is.

## In search results and chat answers {#in-search-and-chat}

- A **search result** that is a passage of an attachment shows the attachment: its icon (or the image itself), its name, the page, slide or
  sheet, its size, and the actions <span class="ci-ui" data-key="AttachmentOpen">Open</span> (images, and PDF files at the passage's page) and
  <span class="ci-ui" data-key="AttachmentDownload">Download</span>.
- A result of a Markdown or HTML page lists <span class="ci-ui" data-key="AttachmentReferences" data-quote="partial">Images and files in this passage</span>:
  the images the passage shows and the files it links, each with a preview and download. A file that is not indexed (missing, its type turned
  off, outside the indexed folders) is listed by its path.
- In the **AI chat**, the sources of an answer carry the same cards, and below the answer
  <span class="ci-ui" data-key="ChatAnswerAttachments">Attachments of the sources</span> collects the attachments of the cited sources: the PDF
  pages and slides the answer is based on, and the images the cited pages show.

Downloads and previews use your own session and are checked per project like every source: you only see attachments of projects you may read.

## The document page of an attachment {#document-page}

Opening an attachment shows the section <span class="ci-ui" data-key="AttachmentSection">Attachment</span> above its text: the image itself
for images, the file's card with open and download, and <span class="ci-ui" data-key="AttachmentIssueLink">Create download link</span>.
The side panel lists the pages that show or link it (<span class="ci-ui" data-key="AttachmentReferencedBy">Shown or linked in</span>) with
the alt text or link text they use.

<Screenshot
  name="search/attachment"
  pending
  alt="The document page of an image of the FastAPI documentation: the image, the file card with open and download, and the pages that show it"
  marks={[
    {n: 1, region: 'preview'},
    {n: 2, region: 'card'},
    {n: 3, region: 'referenced-by'},
  ]}
/>

1. The image itself (images only); select it to open it in a new tab.
2. The file's card: name, type and size, <span class="ci-ui" data-key="AttachmentOpen">Open</span> and
   <span class="ci-ui" data-key="AttachmentDownload">Download</span>.
3. <span class="ci-ui" data-key="AttachmentReferencedBy">Shown or linked in</span>: every page that shows the image or links the file, with
   the line and the alt text or link text.

## Download links {#download-links}

A download link opens the file without signing in, for example to hand it to a colleague's browser or to an AI agent:

- it is valid for a few minutes (settings: 10 by default, 1 to 60);
- it is bound to the user who issued it — it stops working when that user can no longer read the project — and to the indexed version of the
  file: after the file was indexed again with other content, request a new link;
- every link issued is audited (`attachment.download-link-issued`), and so is every download (`attachment.downloaded`); inline previews of
  images and PDF files are not audited, like opening a document.

On the document page, <span class="ci-ui" data-key="AttachmentIssueLink">Create download link</span> shows the new link with the time it expires, and <span class="ci-ui" data-key="AttachmentCopyLink">Copy link</span> copies the full address.

<Screenshot
  name="search/attachment-link"
  pending
  alt="A new download link with its expiry and the button to copy it"
/>

The same actions are available outside the user interface:

| | HTTP API | CLI | MCP |
|---|---|---|---|
| Details (format, pages, referencing pages) | `GET /api/v1/documents/{id}/attachment` | `contextindex documents attachment <id>` | `get_document` (`attachment`) |
| The original file | `GET /api/v1/documents/{id}/file` (`?inline=true` to preview) | `contextindex documents download <id> [--output file]` | – |
| A download link | `POST /api/v1/documents/{id}/download-link` | `contextindex documents download-link <id>` | `get_document` (`downloadLink`) |
| Download with a link | `GET /api/v1/attachments/download?token=…` (no credentials) | – | – |

MCP never returns the raw bytes of a file: `get_document` of an attachment returns its extracted text, what it is (`attachment`: format, media
type, size, pages or slides, image dimensions) and a short-lived `downloadLink`. The link is absolute when the server knows its address
(`ContextIndex:PublicBaseUrl`, or the remote MCP session's request); with the local stdio MCP server it is relative to the web server.

## Settings {#settings}

Administration → Settings → <span class="ci-ui" data-key="Attachments">Attachments</span>:

| Setting | Default | Range |
|---|---|---|
| <span class="ci-ui" data-key="AttachmentsEnabled">Index attachments</span> | on | off removes the indexed attachments in the next run |
| PDF, Word, PowerPoint, Excel files, images: on/off and <span class="ci-ui" data-key="AttachmentMaxSize">Maximum size</span> | on; 100, 50, 200, 50, 25 MB | 1 MB to 4 GB |
| <span class="ci-ui" data-key="AttachmentsInCodeFolders">Also in code folders</span> | off | |
| <span class="ci-ui" data-key="AttachmentPdfEngineReader">Read PDF files in a separate process</span> | on | |
| <span class="ci-ui" data-key="AttachmentOfficeEngineReader">Read Office files with ContextIndex Engine</span> | on | |
| <span class="ci-ui" data-key="AttachmentTimeout">Time limit per file</span> | 120 s | 10 to 1800 s |
| <span class="ci-ui" data-key="AttachmentLinkMinutes">Download links valid for</span> | 10 min | 1 to 60 min |

The maximum file size of the server, project and folder ([Large files](large-files.md)) applies as well: an attachment is indexed when it is
below both limits. Every change of the settings is audited (`settings.updated`). From the command line:
`contextindex settings set --set attachmentPdfMaxMb=200 --set attachmentExcelEnabled=false`.

## Files that are not indexed {#skipped-files}

An attachment is never skipped silently. Each one is listed on the run page and on the project's quality tab with its reason:

| Reason | Meaning |
|---|---|
| <span class="ci-ui" data-key="FileLimitReason_encrypted">Password-protected</span> | A PDF or Office file that needs a password (its content is encrypted). |
| <span class="ci-ui" data-key="FileLimitReason_unreadable">Unreadable</span> | A damaged or truncated file, a file that is not what its extension says, a suspicious container (an Office file that would unpack to more than 1 GB, or with an extreme compression ratio: a *zip bomb*), or an extraction that took longer than the time limit. |
| <span class="ci-ui" data-key="FileLimitReason_attachment-size">Attachment too large</span> | Larger than the maximum size of its type. |

Very long attachments are indexed in part: at most 5,000 pages, slides or sheets per file; the run lists such files with the limit that applied.
A file with more than 8 million characters of text or 2 million spreadsheet cells is not indexed (the previous readers index its first part). Files are read as a stream (a copy in a temporary file when the source cannot
seek, for example a large Git blob), so memory stays bounded whatever their size.
