// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import React, {type ReactNode} from 'react';
import useBaseUrl from '@docusaurus/useBaseUrl';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import BrowserOnly from '@docusaurus/BrowserOnly';
import {useColorMode} from '@docusaurus/theme-common';

type Props = {
  /** Accessible name of the frame, in the page's language. */
  title: string;
  /** Text of the link that opens the explainer on its own, in the page's language. */
  openLabel: string;
};

/** The animated explainer of docs-site/static/explainers/indexing, in the page's language and colour mode. */
function Frame({title, openLabel}: Props): ReactNode {
  const {i18n} = useDocusaurusContext();
  const {colorMode} = useColorMode();
  const src = `${useBaseUrl('/explainers/indexing/index.html')}?lang=${i18n.currentLocale}&theme=${colorMode}`;
  return (
    <>
      <p>
        <a href={src} target="_blank" rel="noopener">{openLabel}</a>
      </p>
      <iframe
        src={src}
        title={title}
        loading="lazy"
        style={{width: '100%', height: '80vh', minHeight: 640, border: '1px solid var(--ifm-color-emphasis-300)', borderRadius: 8}}
      />
    </>
  );
}

export default function IndexingExplainer(props: Props): ReactNode {
  return <BrowserOnly>{() => <Frame {...props} />}</BrowserOnly>;
}
