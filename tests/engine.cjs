const {readFileSync}=require('node:fs');
const {join}=require('node:path');
const db=require('../web/data.json');
const core=readFileSync(join(__dirname,'../web/core.js'),'utf8');
const api=Function(core+'\nreturn {builder,conditionError,levelOf,formatEx,summarize,createLatest,reportIssue,tradeSpec,tradeLink};')();
module.exports={...api,db,logic:api.builder(db)};
