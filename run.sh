#!/usr/bin/env bash
# Casa Lili back-office prototype (JDK 21+ required).
cd "$(dirname "$0")"
if [ -f ./casa-lili-backoffice.jar ]; then
  exec java -jar ./casa-lili-backoffice.jar "$@"
else
  exec java -jar backend/target/casa-lili-backoffice.jar "$@"
fi
