// Lets bootstrap.sh learn the ending that all resource names share.
output suffix string = uniqueString(resourceGroup().id)
