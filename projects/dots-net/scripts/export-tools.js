const fs=require('node:fs');fs.writeFileSync(process.argv[2],JSON.stringify(require('../src/tools').definitions,null,2));
