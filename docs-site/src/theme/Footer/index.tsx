// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import React, {type ReactNode} from 'react';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import {translate} from '@docusaurus/Translate';
import Link from '@docusaurus/Link';
import MadeInSwitzerland from '@site/src/components/MadeInSwitzerland';
import {PRODUCTION_PERFORMANCE, PRODUCTION_WEBSITE, performancePage, siteOrigin, websitePage, websitePages} from '@site/src/components/siteLinks';

/**
 * The website's footer (contextindex-website: Layout/MainLayout.razor, wwwroot/css/site.css), copied 1:1: "Made with ♥ in
 * Switzerland" with the Swiss flag, and the website's links (the explainers, the performance site, privacy, legal notice) and the
 * licence, and "What's new" (the website links it next to Documentation): this site's release notes. A bar over the whole width; its
 * content keeps the width of the top bar.
 */
export default function Footer(): ReactNode {
  const {i18n, siteConfig} = useDocusaurusContext();
  const locale = i18n.currentLocale;
  const website = siteOrigin(siteConfig.customFields?.websiteOrigin, PRODUCTION_WEBSITE);
  const performance = siteOrigin(siteConfig.customFields?.performanceOrigin, PRODUCTION_PERFORMANCE);
  const license = typeof siteConfig.customFields?.licenseUrl === 'string' ? siteConfig.customFields.licenseUrl : '';
  return (
    <footer className="site-footer-bar">
      <div className="site-footer">
        <MadeInSwitzerland />
        <div className="footer-links">
          <a href={websitePage(website, locale, websitePages.howIndexingWorks)} data-testid="footer-how-indexing-works">
            {translate({id: 'ci.site.howIndexingWorks', message: 'How indexing works', description: 'Footer: the website\'s explainer page'})}
          </a>
          <a href={websitePage(website, locale, websitePages.indexingPipeline)} data-testid="footer-indexing-pipeline">
            {translate({id: 'ci.site.indexingPipeline', message: 'Indexing pipeline', description: 'Footer: the website\'s second explainer page'})}
          </a>
          <a href={performancePage(performance, locale)} data-testid="footer-performance">
            {translate({id: 'ci.site.performance', message: 'Performance', description: 'Top bar: the performance site'})}
          </a>
          <a href={websitePage(website, locale, websitePages.privacy)}>
            {translate({id: 'ci.site.privacy', message: 'Privacy', description: 'Footer: the website\'s privacy page'})}
          </a>
          <a href={websitePage(website, locale, websitePages.legal)}>
            {translate({id: 'ci.site.legal', message: 'Legal notice', description: 'Footer: the website\'s legal notice'})}
          </a>
          <Link to="/docs/release-notes" data-testid="footer-whats-new">
            {translate({id: 'ci.site.whatsNew', message: "What's new", description: 'Footer: the release notes page of the documentation'})}
          </Link>
          {license && (
            <a className="license-link" href={license}>
              {translate({id: 'ci.site.license', message: 'License', description: 'Footer: the licence text of ContextIndex'})}
            </a>
          )}
        </div>
      </div>
    </footer>
  );
}
