// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import React, {type ReactNode} from 'react';
import Link from '@docusaurus/Link';
import Layout from '@theme/Layout';
import Translate, {translate} from '@docusaurus/Translate';
import useBaseUrl from '@docusaurus/useBaseUrl';
import styles from './index.module.css';

type Section = {to: string; title: ReactNode; text: ReactNode; tag: string; wide?: boolean};

const sections: Section[] = [
  {
    to: '/docs/getting-started',
    tag: '01',
    wide: true,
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
    wide: true,
    title: <Translate id="home.section.troubleshooting.title">Troubleshooting</Translate>,
    text: (
      <Translate id="home.section.troubleshooting.text">
        Every message the product shows, why it appears and how to solve it, step by step.
      </Translate>
    ),
  },
];

export default function Home(): ReactNode {
  const mark = useBaseUrl('img/brand/contextindex-mark-dark.svg');
  const markLight = useBaseUrl('img/brand/contextindex-mark-light.svg');
  return (
    <Layout
      title={translate({id: 'home.title', message: 'Documentation'})}
      description={translate({id: 'home.description', message: 'The manual of ContextIndex: install, use, administer and extend it.'})}>
      <main className={styles.page}>
        <section className={styles.hero}>
          <div className={styles.grid} aria-hidden="true" />
          <div className={styles.glow} aria-hidden="true" />
          <div className={styles.heroInner}>
            <img src={mark} alt="" className={`${styles.mark} ci-only-dark`} width={72} height={72} />
            <img src={markLight} alt="" className={`${styles.mark} ci-only-light`} width={72} height={72} />
            <span className={styles.eyebrow}>
              <Translate id="home.eyebrow">Documentation · preview</Translate>
            </span>
            <h1 className={styles.title}>
              <Translate id="home.headline">The ContextIndex manual</Translate>
            </h1>
            <p className={styles.lead}>
              <Translate id="home.lead">
                Install it, use every screen, administer it and extend it. Written like the manual of a device: every control, every
                setting, every message and its solution.
              </Translate>
            </p>
            <div className={styles.actions}>
              <Link className={styles.primary} to="/docs/getting-started/first-run-setup">
                <span>
                  <Translate id="home.cta.setup">First-run setup</Translate>
                </span>
                <span className={styles.arrow} aria-hidden="true">
                  →
                </span>
              </Link>
              <Link className={styles.secondary} to="/docs/getting-started">
                <Translate id="home.cta.start">Getting started</Translate>
              </Link>
            </div>
          </div>
        </section>

        <section className={styles.sections} aria-label={translate({id: 'home.sections', message: 'Sections of the documentation'})}>
          {sections.map(section => (
            <Link key={section.to} to={section.to} className={`${styles.card} ${section.wide ? styles.wide : ''}`}>
              <span className={styles.cardCore}>
                <span className={styles.tag}>{section.tag}</span>
                <span className={styles.cardTitle}>{section.title}</span>
                <span className={styles.cardText}>{section.text}</span>
              </span>
            </Link>
          ))}
        </section>
      </main>
    </Layout>
  );
}
