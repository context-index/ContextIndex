import React, {type ReactNode} from 'react';
import MadeInSwitzerland from '@site/src/components/MadeInSwitzerland';

/** Footer bottom line: "Made with ♥ in Switzerland" and the copyright from the site configuration. */
export default function FooterCopyright({copyright}: {copyright: string}): ReactNode {
  return (
    <div className="footer__copyright ci-footer-bottom">
      <MadeInSwitzerland />
      <span className="ci-footer-copyright">{copyright}</span>
    </div>
  );
}
