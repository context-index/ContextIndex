// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import React, {useState, type ReactNode} from 'react';
import Link from '@docusaurus/Link';
import useBaseUrl from '@docusaurus/useBaseUrl';
import Layout from '@theme/Layout';
import Translate, {translate} from '@docusaurus/Translate';
import clsx from 'clsx';
import styles from './index.module.css';

type Section = {to: string; title: ReactNode; text: ReactNode; tag: string};

const sections: Section[] = [
  {
    to: '/docs/getting-started',
    tag: '01',
    title: <Translate id="home.section.start.title">Getting started</Translate>,
    text: (
      <Translate id="home.section.start.text">
        From the download to the first search: requirements, first-run setup and the concepts behind projects, chunks and evidence.
      </Translate>
    ),
  },
  {
    to: '/docs/user-guide',
    tag: '02',
    title: <Translate id="home.section.guide.title">User guide</Translate>,
    text: <Translate id="home.section.guide.text">Every screen, component by component, with what each control does.</Translate>,
  },
  {
    to: '/docs/administration',
    tag: '03',
    title: <Translate id="home.section.admin.title">Administration & configuration</Translate>,
    text: <Translate id="home.section.admin.text">Users, databases, notifications and every configuration key.</Translate>,
  },
  {
    to: '/docs/installation',
    tag: '04',
    title: <Translate id="home.section.install.title">Installation</Translate>,
    text: <Translate id="home.section.install.text">Windows, Linux, macOS and Docker, with SQLite or PostgreSQL.</Translate>,
  },
  {
    to: '/docs/developer-guide',
    tag: '05',
    title: <Translate id="home.section.dev.title">Developer guide</Translate>,
    text: <Translate id="home.section.dev.text">The solution, the projects to start, Aspire, tests and architecture.</Translate>,
  },
  {
    to: '/docs/cli',
    tag: '06',
    title: <Translate id="home.section.cli.title">CLI reference</Translate>,
    text: <Translate id="home.section.cli.text">Index, search and administer from the command line.</Translate>,
  },
  {
    to: '/docs/mcp',
    tag: '07',
    title: <Translate id="home.section.mcp.title">MCP</Translate>,
    text: <Translate id="home.section.mcp.text">Give coding agents your project knowledge, read-only.</Translate>,
  },
  {
    to: '/docs/http-api',
    tag: '08',
    title: <Translate id="home.section.api.title">HTTP API</Translate>,
    text: <Translate id="home.section.api.text">The versioned API under /api/v1 and its interactive reference.</Translate>,
  },
  {
    to: '/docs/troubleshooting',
    tag: '09',
    title: <Translate id="home.section.troubleshooting.title">Troubleshooting</Translate>,
    text: (
      <Translate id="home.section.troubleshooting.text">
        Every message the product shows, why it appears and how to solve it, step by step.
      </Translate>
    ),
  },
];

const VIDEO_ID = 'CbO4Fdy7XvA';
const VIDEO_MP4 =
  'https://huggingface.co/datasets/context-index/media/resolve/main/videos/intro/2026-12-06/en/contextindex-intro-v5.en.mp4';

/* The intro video, click-to-load: until the click the page holds only the self-hosted poster, so nothing is requested from YouTube. */
function IntroVideo(): ReactNode {
  const [playing, setPlaying] = useState(false);
  const poster = useBaseUrl('/img/intro/contextindex-intro-v5.poster.webp');
  const title = translate({id: 'home.video.title', message: 'ContextIndex intro video'});
  return (
    <section className={styles.video} aria-label={title}>
      <div className={styles.frame}>
        {playing ? (
          <iframe
            // The button that had the focus is gone: the player takes it over.
            ref={frame => frame?.focus()}
            src={`https://www.youtube-nocookie.com/embed/${VIDEO_ID}?autoplay=1`}
            title={title}
            loading="lazy"
            allow="autoplay; encrypted-media; picture-in-picture; fullscreen"
            referrerPolicy="strict-origin-when-cross-origin"
            allowFullScreen
          />
        ) : (
          <button
            type="button"
            className={styles.poster}
            aria-label={translate({id: 'home.video.play', message: 'Play the intro video (1:48), loads YouTube'})}
            onClick={() => setPlaying(true)}>
            <img src={poster} alt="" width="1280" height="720" />
            <span className={styles.play} aria-hidden="true">
              <svg viewBox="0 0 24 24" width="28" height="28" fill="currentColor">
                <path d="M8 5v14l11-7z" />
              </svg>
            </span>
          </button>
        )}
      </div>
      <p className={styles.videoNote}>
        <span>
          <Translate id="home.video.note">Playing loads the video from YouTube.</Translate>
        </span>
        <Link href={`https://youtu.be/${VIDEO_ID}`}>
          <Translate id="home.video.youtube">Watch on YouTube</Translate>
        </Link>
        <Link href={VIDEO_MP4}>
          <Translate id="home.video.mp4">MP4 file</Translate>
        </Link>
      </p>
    </section>
  );
}

/*
 * The documentation's home page in the website's visual language (contextindex-website: wwwroot/css/home.css): the hero with the eyebrow,
 * the display headline, the introduction and the two buttons, then the intro video and the sections as feature cards. Styles: index.module.css.
 */
export default function Home(): ReactNode {
  return (
    <Layout
      title={translate({id: 'home.title', message: 'Documentation'})}
      description={translate({id: 'home.description', message: 'The manual of ContextIndex: install, use, administer and extend it.'})}>
      <main className={clsx('site-shell', styles.page)}>
        <section className={styles.hero}>
          <div className={styles.backdrop} aria-hidden="true" />
          <div className={styles.heroCopy}>
            <p className={styles.eyebrow}>
              <i aria-hidden="true" />
              <Translate id="home.eyebrow">Documentation · preview</Translate>
            </p>
            <h1 className={styles.title}>
              <Translate id="home.headline">The ContextIndex manual</Translate>
            </h1>
            <p className={styles.intro}>
              <Translate id="home.lead">
                Install it, use every screen, administer it and extend it. Written like the manual of a device: every control, every
                setting, every message and its solution.
              </Translate>
            </p>
            <div className={styles.actions}>
              <Link className={clsx(styles.button, styles.primary)} to="/docs/getting-started/first-run-setup">
                <Translate id="home.cta.setup">First-run setup</Translate>
                <svg className={styles.forward} viewBox="0 0 24 24" width="18" height="18" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                  <path d="M5 12h14M13 6l6 6-6 6" />
                </svg>
              </Link>
              <Link className={clsx(styles.button, styles.secondary)} to="/docs/getting-started">
                <Translate id="home.cta.start">Getting started</Translate>
              </Link>
            </div>
          </div>
        </section>

        <IntroVideo />

        <section className={styles.sections} aria-label={translate({id: 'home.sections', message: 'Sections of the documentation'})}>
          <ul className={styles.grid} role="list">
            {sections.map(section => (
              <li key={section.to} className={styles.card}>
                <span className={styles.icon} aria-hidden="true">
                  {section.tag}
                </span>
                <h2 className={styles.cardTitle}>
                  <Link to={section.to}>{section.title}</Link>
                </h2>
                <p className={styles.cardText}>{section.text}</p>
              </li>
            ))}
          </ul>
        </section>
      </main>
    </Layout>
  );
}
