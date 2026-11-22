import ComponentTypes from '@theme-original/NavbarItem/ComponentTypes';
import React, {type ReactNode} from 'react';
import MadeInSwitzerland from '@site/src/components/MadeInSwitzerland';

/** The header's "Made with ♥ in Switzerland" item (navbar item type `custom-madeInSwitzerland`). */
function MadeInSwitzerlandNavbarItem({mobile}: {mobile?: boolean}): ReactNode {
  return (
    <div className={mobile ? 'menu__list-item ci-made-in-mobile' : 'navbar__item ci-made-in-navbar'}>
      <MadeInSwitzerland />
    </div>
  );
}

export default {
  ...ComponentTypes,
  'custom-madeInSwitzerland': MadeInSwitzerlandNavbarItem,
};
