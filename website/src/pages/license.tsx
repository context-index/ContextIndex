import React, {type ReactNode} from 'react';
import Layout from '@theme/Layout';
import Translate, {translate} from '@docusaurus/Translate';

/**
 * PLACEHOLDER: the "License" link opens this page while LICENSE_URL in docusaurus.config.ts is null. When the license is final,
 * set LICENSE_URL to the published license text; the header and footer links then point there instead.
 */
export default function LicensePending(): ReactNode {
  return (
    <Layout title={translate({id: 'license.title', message: 'License pending'})} noFooter={false}>
      <main className="container margin-vert--xl" style={{maxWidth: 760}}>
        <span className="badge badge--warning" data-placeholder="license">
          <Translate id="license.badge">Placeholder</Translate>
        </span>
        <h1 style={{marginTop: '1rem'}}>
          <Translate id="license.heading">License pending</Translate>
        </h1>
        <p>
          <Translate id="license.text">
            The license of ContextIndex has not been published yet. This page will be replaced by a link to the license text.
          </Translate>
        </p>
      </main>
    </Layout>
  );
}
